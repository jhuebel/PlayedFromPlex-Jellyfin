using System.Text.Json.Serialization;

namespace PlayedFromPlexJellyfin.PlexClient.Models
{
    // An entry from Plex's /library/sections endpoint.
    public class PlexLibrarySection
    {
        [JsonPropertyName("key")]
        public string Key { get; set; } = string.Empty;

        [JsonPropertyName("title")]
        public string Title { get; set; } = string.Empty;

        // "movie" or "show" (also "artist", "photo", etc. for library types we don't sync).
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;
    }
}
