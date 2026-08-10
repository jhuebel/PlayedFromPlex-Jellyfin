using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;
using PlayedFromPlexJellyfin.Configuration;
using PlayedFromPlexJellyfin.PlexClient;
using PlayedFromPlexJellyfin.PlexClient.Models;

namespace PlayedFromPlexJellyfin.Sync
{
    public class SyncEngine
    {
        private readonly ILibraryManager _libraryManager;
        private readonly IUserManager _userManager;
        private readonly IUserDataManager _userDataManager;
        private readonly ILogger _logger;

        public SyncEngine(ILibraryManager libraryManager, IUserManager userManager, IUserDataManager userDataManager, ILogger logger)
        {
            _libraryManager = libraryManager;
            _userManager = userManager;
            _userDataManager = userDataManager;
            _logger = logger;
        }

        public async Task<SyncResult> RunSyncAsync(PluginConfiguration config, CancellationToken cancellationToken, IProgress<double> progress = null)
        {
            var result = new SyncResult();

            if (string.IsNullOrWhiteSpace(config.PlexServerUrl) || string.IsNullOrWhiteSpace(config.PlexToken))
            {
                result.Warnings.Add("Plex server URL or token is not configured.");
                return result;
            }

            var mappings = (config.UserMappings ?? Array.Empty<PlexUserMapping>()).ToList();
            if (mappings.Count == 0)
            {
                result.Warnings.Add("No Plex-to-Jellyfin user mappings are configured.");
                return result;
            }

            var options = new SyncOptions
            {
                SyncResumePosition = config.SyncResumePosition,
                SyncPlayCount = config.SyncPlayCount,
                OverwriteUnwatchedOnJellyfin = config.OverwriteUnwatchedOnJellyfin,
                UseTitleYearFallbackMatch = config.UseTitleYearFallbackMatch
            };

            var plexClient = new PlexServerClient(config.PlexServerUrl, config.PlexToken, _logger);

            string machineIdentifier;
            IReadOnlyList<PlexLibrarySection> sections;
            try
            {
                (machineIdentifier, _) = await plexClient.TestConnectionAsync(cancellationToken).ConfigureAwait(false);
                sections = await plexClient.GetLibrarySectionsAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (PlexClientException ex)
            {
                _logger.LogError(ex, "Failed to connect to Plex");
                result.Warnings.Add($"Could not connect to Plex: {ex.Message}");
                return result;
            }

            var movieSectionKeys = sections
                .Where(s => string.Equals(s.Type, "movie", StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Key)
                .ToList();
            var showSectionKeys = sections
                .Where(s => string.Equals(s.Type, "show", StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Key)
                .ToList();

            var movies = _libraryManager
                .GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { BaseItemKind.Movie }, Recursive = true })
                .OfType<Movie>()
                .ToList();
            var seriesList = _libraryManager
                .GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { BaseItemKind.Series }, Recursive = true })
                .OfType<Series>()
                .ToList();
            var episodes = _libraryManager
                .GetItemList(new InternalItemsQuery { IncludeItemTypes = new[] { BaseItemKind.Episode }, Recursive = true })
                .OfType<Episode>()
                .ToList();

            var episodesBySeriesId = episodes
                .Where(e => e.SeriesId != Guid.Empty)
                .GroupBy(e => e.SeriesId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var matcher = new ProviderIdMatcher(movies, seriesList);

            var percentPerUser = 100.0 / mappings.Count;
            double currentProgress = 0;

            foreach (var mapping in mappings)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    await SyncForUserAsync(
                            plexClient, config.PlexToken, mapping, machineIdentifier, movieSectionKeys, showSectionKeys,
                            matcher, episodesBySeriesId, options, result, cancellationToken)
                        .ConfigureAwait(false);
                    result.UsersProcessed++;
                }
                catch (PlexClientException ex)
                {
                    _logger.LogError(ex, "Error syncing Plex data for mapping {User}", mapping.PlexUsername);
                    result.Warnings.Add($"Failed to sync for Plex user '{mapping.PlexUsername}': {ex.Message}");
                }

                currentProgress += percentPerUser;
                progress?.Report(currentProgress);
            }

            return result;
        }

        private async Task SyncForUserAsync(
            PlexServerClient plexClient,
            string ownerToken,
            PlexUserMapping mapping,
            string machineIdentifier,
            List<string> movieSectionKeys,
            List<string> showSectionKeys,
            ProviderIdMatcher matcher,
            Dictionary<Guid, List<Episode>> episodesBySeriesId,
            SyncOptions options,
            SyncResult result,
            CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(mapping.JellyfinUserId, out var jellyfinUserGuid))
            {
                result.Warnings.Add($"Mapping for Plex user '{mapping.PlexUsername}' has an invalid Jellyfin user id.");
                return;
            }

            var jellyfinUser = _userManager.GetUserById(jellyfinUserGuid);
            if (jellyfinUser == null)
            {
                result.Warnings.Add($"Jellyfin user for mapping '{mapping.PlexUsername}' no longer exists.");
                return;
            }

            var effectiveToken = ownerToken;
            if (mapping.IsHomeUser)
            {
                // The switched token is a plex.tv *account* token; it isn't accepted by the
                // Plex Media Server's own API. Exchange it for a server-scoped access token
                // (see GetServerAccessTokenAsync for why) before using it against /library/....
                var accountToken = await plexClient
                    .SwitchToHomeUserTokenAsync(ownerToken, mapping.PlexUserId, cancellationToken)
                    .ConfigureAwait(false);
                effectiveToken = await plexClient
                    .GetServerAccessTokenAsync(accountToken, machineIdentifier, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (mapping.IsFriend)
            {
                // A friend's shared_servers grant already carries a server-scoped access token -
                // no switch/exchange step needed (see GetFriendAccessTokenAsync for why).
                effectiveToken = await plexClient
                    .GetFriendAccessTokenAsync(mapping.PlexUserId, machineIdentifier, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                _logger.LogWarning(
                    "Mapping for Plex user '{User}' is neither a Home/managed user nor a friend; watched data will mirror the server owner account.",
                    mapping.PlexUsername);
            }

            foreach (var sectionKey in movieSectionKeys)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IReadOnlyList<PlexMetadata> plexMovies;
                try
                {
                    plexMovies = await plexClient.GetAllMoviesAsync(sectionKey, effectiveToken, cancellationToken).ConfigureAwait(false);
                }
                catch (PlexClientException ex)
                {
                    // Plex's per-library sharing means a mapped user may not have access to every
                    // section the owner sees (e.g. a personal library excluded from a Home profile).
                    // Skip just this section rather than aborting the whole user's sync.
                    _logger.LogWarning(
                        "Skipping movie section {Section} for Plex user '{User}': {Message}", sectionKey, mapping.PlexUsername, ex.Message);
                    result.Warnings.Add($"Plex user '{mapping.PlexUsername}' has no access to movie section {sectionKey}, skipped.");
                    continue;
                }

                foreach (var plexMovie in plexMovies)
                {
                    if (!HasWatchData(plexMovie))
                    {
                        continue;
                    }

                    var matched = matcher.MatchMovie(plexMovie, options.UseTitleYearFallbackMatch);
                    if (matched == null)
                    {
                        result.ItemsUnmatched++;
                        _logger.LogDebug("No Jellyfin match for Plex movie '{Title}' ({Year})", plexMovie.Title, plexMovie.Year);
                        continue;
                    }

                    if (ApplyUserData(jellyfinUser, matched, plexMovie, options))
                    {
                        result.MoviesUpdated++;
                    }
                }
            }

            foreach (var sectionKey in showSectionKeys)
            {
                cancellationToken.ThrowIfCancellationRequested();

                IReadOnlyList<PlexMetadata> plexShows;
                try
                {
                    plexShows = await plexClient.GetAllShowsAsync(sectionKey, effectiveToken, cancellationToken).ConfigureAwait(false);
                }
                catch (PlexClientException ex)
                {
                    _logger.LogWarning(
                        "Skipping show section {Section} for Plex user '{User}': {Message}", sectionKey, mapping.PlexUsername, ex.Message);
                    result.Warnings.Add($"Plex user '{mapping.PlexUsername}' has no access to show section {sectionKey}, skipped.");
                    continue;
                }

                foreach (var plexShow in plexShows)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var matchedSeries = matcher.MatchSeries(plexShow, options.UseTitleYearFallbackMatch);
                    if (matchedSeries == null)
                    {
                        _logger.LogDebug("No Jellyfin match for Plex show '{Title}' ({Year})", plexShow.Title, plexShow.Year);
                        continue;
                    }

                    if (!episodesBySeriesId.TryGetValue(matchedSeries.Id, out var jellyfinEpisodes) || jellyfinEpisodes.Count == 0)
                    {
                        continue;
                    }

                    IReadOnlyList<PlexMetadata> plexEpisodes;
                    try
                    {
                        plexEpisodes = await plexClient
                            .GetAllEpisodesForShowAsync(plexShow.RatingKey, effectiveToken, cancellationToken)
                            .ConfigureAwait(false);
                    }
                    catch (PlexClientException ex)
                    {
                        _logger.LogWarning(
                            "Skipping episodes for '{Show}' for Plex user '{User}': {Message}", plexShow.Title, mapping.PlexUsername, ex.Message);
                        continue;
                    }

                    foreach (var plexEpisode in plexEpisodes)
                    {
                        if (!HasWatchData(plexEpisode))
                        {
                            continue;
                        }

                        var matchedEpisode = jellyfinEpisodes.FirstOrDefault(e =>
                            e.ParentIndexNumber == plexEpisode.ParentIndex && e.IndexNumber == plexEpisode.Index);

                        if (matchedEpisode == null)
                        {
                            result.ItemsUnmatched++;
                            _logger.LogDebug(
                                "No Jellyfin episode match for '{Show}' S{Season}E{Episode}",
                                plexShow.Title, plexEpisode.ParentIndex, plexEpisode.Index);
                            continue;
                        }

                        if (ApplyUserData(jellyfinUser, matchedEpisode, plexEpisode, options))
                        {
                            result.EpisodesUpdated++;
                        }
                    }
                }
            }
        }

        private static bool HasWatchData(PlexMetadata item) =>
            item.IsWatched || (item.ViewOffset.HasValue && item.ViewOffset.Value > 0);

        private bool ApplyUserData(User jellyfinUser, BaseItem jellyfinItem, PlexMetadata plexItem, SyncOptions options)
        {
            UserItemData userData;
            try
            {
                userData = _userDataManager.GetUserData(jellyfinUser, jellyfinItem);
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Could not read Jellyfin user data for '{Name}': {Message}", jellyfinItem.Name, ex.Message);
                return false;
            }

            var changed = false;
            var plexWatched = plexItem.IsWatched;

            if (plexWatched && !userData.Played)
            {
                userData.Played = true;
                changed = true;
            }
            else if (!plexWatched && userData.Played && options.OverwriteUnwatchedOnJellyfin)
            {
                userData.Played = false;
                changed = true;
            }

            if (options.SyncPlayCount)
            {
                var playCount = Math.Max(plexItem.ViewCount ?? 0, userData.PlayCount);
                if (playCount != userData.PlayCount)
                {
                    userData.PlayCount = playCount;
                    changed = true;
                }
            }

            if (plexItem.LastViewedAt.HasValue)
            {
                var plexLast = DateTimeOffset.FromUnixTimeSeconds(plexItem.LastViewedAt.Value).UtcDateTime;
                var newest = userData.LastPlayedDate.HasValue && userData.LastPlayedDate.Value > plexLast
                    ? userData.LastPlayedDate.Value
                    : plexLast;

                if (userData.LastPlayedDate != newest)
                {
                    userData.LastPlayedDate = newest;
                    changed = true;
                }
            }

            if (options.SyncResumePosition && !plexWatched && plexItem.ViewOffset.HasValue && plexItem.ViewOffset.Value > 0)
            {
                var ticks = TimeSpan.FromMilliseconds(plexItem.ViewOffset.Value).Ticks;
                if (userData.PlaybackPositionTicks != ticks)
                {
                    userData.PlaybackPositionTicks = ticks;
                    changed = true;
                }
            }
            else if (plexWatched && userData.PlaybackPositionTicks != 0)
            {
                userData.PlaybackPositionTicks = 0;
                changed = true;
            }

            if (!changed)
            {
                return false;
            }

            try
            {
                _userDataManager.SaveUserData(jellyfinUser, jellyfinItem, userData, UserDataSaveReason.Import, CancellationToken.None);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Failed to save Jellyfin user data for '{Name}': {Message}", jellyfinItem.Name, ex.Message);
                return false;
            }
        }
    }
}
