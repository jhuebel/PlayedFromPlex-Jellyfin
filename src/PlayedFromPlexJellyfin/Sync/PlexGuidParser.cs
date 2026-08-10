using System;
using System.Collections.Generic;
using PlayedFromPlexJellyfin.PlexClient.Models;

namespace PlayedFromPlexJellyfin.Sync
{
    public static class PlexGuidParser
    {
        // Extracts bare IMDb/TMDb/TVDb ids from a Plex item's Guids[] array
        // (modern agent, e.g. "imdb://tt0111161", "tmdb://278", "tvdb://12345").
        public static (string Imdb, string Tmdb, string Tvdb) ParseExternalIds(PlexMetadata item)
        {
            string imdb = null, tmdb = null, tvdb = null;

            foreach (var guid in item.Guids ?? new List<PlexGuid>())
            {
                if (string.IsNullOrEmpty(guid?.Id))
                {
                    continue;
                }

                var separatorIndex = guid.Id.IndexOf("://", StringComparison.Ordinal);
                if (separatorIndex < 0)
                {
                    continue;
                }

                var scheme = guid.Id.Substring(0, separatorIndex);
                var value = guid.Id.Substring(separatorIndex + 3);

                if (string.Equals(scheme, "imdb", StringComparison.OrdinalIgnoreCase))
                {
                    imdb = value;
                }
                else if (string.Equals(scheme, "tmdb", StringComparison.OrdinalIgnoreCase))
                {
                    tmdb = value;
                }
                else if (string.Equals(scheme, "tvdb", StringComparison.OrdinalIgnoreCase))
                {
                    tvdb = value;
                }
            }

            return (imdb, tmdb, tvdb);
        }
    }
}
