using System;
using System.Collections.Generic;
using System.Text;

namespace PlayedFromPlexJellyfin.PlexClient
{
    internal static class PlexUriBuilder
    {
        public static string Build(string baseUrl, string path, string token, IDictionary<string, string> extraParams = null)
        {
            var trimmedBase = baseUrl.TrimEnd('/');
            var trimmedPath = path.StartsWith("/", StringComparison.Ordinal) ? path : "/" + path;

            var query = new StringBuilder();
            AppendParam(query, "X-Plex-Token", token);

            if (extraParams != null)
            {
                foreach (var kvp in extraParams)
                {
                    AppendParam(query, kvp.Key, kvp.Value);
                }
            }

            return trimmedBase + trimmedPath + "?" + query;
        }

        private static void AppendParam(StringBuilder query, string key, string value)
        {
            if (query.Length > 0)
            {
                query.Append('&');
            }

            query.Append(Uri.EscapeDataString(key)).Append('=').Append(Uri.EscapeDataString(value ?? string.Empty));
        }
    }
}
