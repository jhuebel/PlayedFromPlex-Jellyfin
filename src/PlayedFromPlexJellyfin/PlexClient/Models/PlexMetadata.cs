using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PlayedFromPlexJellyfin.PlexClient.Models
{
    // A single Movie/Show/Season/Episode entry as returned by Plex's
    // /library/sections/{key}/all and /library/metadata/{ratingKey}/allLeaves endpoints.
    public class PlexMetadata
    {
        [JsonPropertyName("ratingKey")]
        public string RatingKey { get; set; } = string.Empty;

        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("year")]
        public int? Year { get; set; }

        [JsonPropertyName("viewCount")]
        public int? ViewCount { get; set; }

        // Milliseconds into the item, present while it's a partially-watched/in-progress item.
        [JsonPropertyName("viewOffset")]
        public long? ViewOffset { get; set; }

        // Unix seconds.
        [JsonPropertyName("lastViewedAt")]
        public long? LastViewedAt { get; set; }

        // Season number, episodes only.
        [JsonPropertyName("parentIndex")]
        public int? ParentIndex { get; set; }

        // Episode (or season) number.
        [JsonPropertyName("index")]
        public int? Index { get; set; }

        // Parent show's ratingKey, episodes only.
        [JsonPropertyName("grandparentRatingKey")]
        public string GrandparentRatingKey { get; set; } = string.Empty;

        // Plex's own internal agent guid (e.g. "plex://movie/..."), not an external provider id.
        [JsonPropertyName("guid")]
        public string Guid { get; set; } = string.Empty;

        // External provider ids (imdb/tmdb/tvdb), present on newer Plex Media Server versions.
        [JsonPropertyName("Guid")]
        public List<PlexGuid> Guids { get; set; } = new List<PlexGuid>();

        public bool IsWatched => ViewCount.HasValue && ViewCount.Value > 0;
    }
}
