using System.Collections.Generic;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using PlayedFromPlexJellyfin.PlexClient.Models;

namespace PlayedFromPlexJellyfin.Sync
{
    // Builds provider-id lookup indexes over the Jellyfin library once per sync run so that
    // matching each Plex item is O(1) instead of a repeated library scan. Also owns the
    // title/year fallback so callers just hand it a Plex item and get back a Jellyfin match (or null).
    public class ProviderIdMatcher
    {
        private readonly IReadOnlyList<Movie> _movies;
        private readonly IReadOnlyList<Series> _series;
        private readonly Dictionary<(string Provider, string Id), Movie> _moviesByProviderId;
        private readonly Dictionary<(string Provider, string Id), Series> _seriesByProviderId;

        public ProviderIdMatcher(IReadOnlyList<Movie> movies, IReadOnlyList<Series> series)
        {
            _movies = movies;
            _series = series;
            _moviesByProviderId = BuildIndex(movies);
            _seriesByProviderId = BuildIndex(series);
        }

        public Movie MatchMovie(PlexMetadata plexItem, bool useTitleYearFallback)
        {
            var (imdb, tmdb, tvdb) = PlexGuidParser.ParseExternalIds(plexItem);
            var matched = TryMatch(_moviesByProviderId, imdb, tmdb, tvdb);

            if (matched == null && useTitleYearFallback)
            {
                matched = TitleYearMatcher.Find(plexItem.Title, plexItem.Year, _movies);
            }

            return matched;
        }

        public Series MatchSeries(PlexMetadata plexItem, bool useTitleYearFallback)
        {
            var (imdb, tmdb, tvdb) = PlexGuidParser.ParseExternalIds(plexItem);
            var matched = TryMatch(_seriesByProviderId, imdb, tmdb, tvdb);

            if (matched == null && useTitleYearFallback)
            {
                matched = TitleYearMatcher.Find(plexItem.Title, plexItem.Year, _series);
            }

            return matched;
        }

        private static Dictionary<(string, string), T> BuildIndex<T>(IReadOnlyList<T> items) where T : BaseItem
        {
            var index = new Dictionary<(string, string), T>();

            foreach (var item in items)
            {
                if (item.ProviderIds == null)
                {
                    continue;
                }

                foreach (var kvp in item.ProviderIds)
                {
                    if (!string.IsNullOrEmpty(kvp.Value))
                    {
                        index[(kvp.Key.ToLowerInvariant(), kvp.Value)] = item;
                    }
                }
            }

            return index;
        }

        private static T TryMatch<T>(Dictionary<(string, string), T> index, string imdb, string tmdb, string tvdb)
            where T : class
        {
            if (!string.IsNullOrEmpty(imdb) && index.TryGetValue(("imdb", imdb), out var byImdb))
            {
                return byImdb;
            }

            if (!string.IsNullOrEmpty(tmdb) && index.TryGetValue(("tmdb", tmdb), out var byTmdb))
            {
                return byTmdb;
            }

            if (!string.IsNullOrEmpty(tvdb) && index.TryGetValue(("tvdb", tvdb), out var byTvdb))
            {
                return byTvdb;
            }

            return null;
        }
    }
}
