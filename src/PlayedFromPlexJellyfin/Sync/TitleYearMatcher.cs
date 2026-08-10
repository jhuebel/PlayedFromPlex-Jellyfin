using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrowser.Controller.Entities;

namespace PlayedFromPlexJellyfin.Sync
{
    // Fallback matcher used when a Plex item has no external provider id matching anything
    // in the Jellyfin library. Never guesses across an ambiguous set of candidates.
    public static class TitleYearMatcher
    {
        public static T Find<T>(string title, int? plexYear, IReadOnlyList<T> candidates) where T : BaseItem
        {
            var normalizedTitle = Normalize(title);
            var titleMatches = candidates.Where(c => Normalize(c.Name) == normalizedTitle).ToList();

            if (titleMatches.Count == 0)
            {
                return null;
            }

            var yearMatches = titleMatches
                .Where(c => plexYear.HasValue && c.ProductionYear.HasValue && c.ProductionYear == plexYear)
                .ToList();

            if (yearMatches.Count == 1)
            {
                return yearMatches[0];
            }

            if (yearMatches.Count > 1)
            {
                return null; // ambiguous even with year, don't guess
            }

            if (titleMatches.Count == 1)
            {
                var only = titleMatches[0];
                // Only accept a title-only match when year can't be strictly compared on both sides.
                // If both sides have a year and it didn't match above, this isn't the same item.
                if (!plexYear.HasValue || !only.ProductionYear.HasValue)
                {
                    return only;
                }
            }

            return null;
        }

        private static string Normalize(string title)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                return string.Empty;
            }

            var stripped = new string(title.Where(c => char.IsLetterOrDigit(c) || char.IsWhiteSpace(c)).ToArray())
                .Trim()
                .ToLowerInvariant();

            if (stripped.StartsWith("the ", StringComparison.Ordinal))
            {
                stripped = stripped.Substring(4);
            }
            else if (stripped.StartsWith("a ", StringComparison.Ordinal))
            {
                stripped = stripped.Substring(2);
            }

            return string.Join(" ", stripped.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
