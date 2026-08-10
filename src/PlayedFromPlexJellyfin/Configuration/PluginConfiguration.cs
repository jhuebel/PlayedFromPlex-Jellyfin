using System;
using MediaBrowser.Model.Plugins;

namespace PlayedFromPlexJellyfin.Configuration
{
    public class PluginConfiguration : BasePluginConfiguration
    {
        public string PlexServerUrl { get; set; } = string.Empty;

        public string PlexToken { get; set; } = string.Empty;

        public PlexUserMapping[] UserMappings { get; set; } = Array.Empty<PlexUserMapping>();

        public bool SyncResumePosition { get; set; } = true;

        public bool SyncPlayCount { get; set; } = true;

        // Sync is additive by default: it will mark items played based on Plex, but
        // never un-marks something Jellyfin already has as played just because Plex lacks
        // watched data for it (e.g. item removed from Plex, or a missed scrobble).
        public bool OverwriteUnwatchedOnJellyfin { get; set; }

        public int SyncIntervalHours { get; set; } = 6;

        public bool UseTitleYearFallbackMatch { get; set; } = true;

        public DateTimeOffset? LastSuccessfulSyncUtc { get; set; }

        public string LastSyncSummary { get; set; } = string.Empty;
    }
}
