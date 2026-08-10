using System.Text.Json.Serialization;

namespace PlayedFromPlexJellyfin.PlexClient.Models
{
    // One entry of a Plex item's external-id array, e.g. { "id": "imdb://tt0111161" }.
    public class PlexGuid
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;
    }
}
