using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PlayedFromPlexJellyfin.PlexClient.Models
{
    // Plex wraps every /library/... response in a "MediaContainer" root object.
    // Depending on the endpoint, the item array is keyed "Metadata" (movies/shows/episodes)
    // or "Directory" (library sections).
    public class PlexMediaContainer<T>
    {
        [JsonPropertyName("MediaContainer")]
        public PlexMediaContainerBody<T> MediaContainer { get; set; } = new PlexMediaContainerBody<T>();
    }

    public class PlexMediaContainerBody<T>
    {
        [JsonPropertyName("size")]
        public int Size { get; set; }

        [JsonPropertyName("machineIdentifier")]
        public string MachineIdentifier { get; set; } = string.Empty;

        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("Metadata")]
        public List<T> Metadata { get; set; } = new List<T>();

        [JsonPropertyName("Directory")]
        public List<T> Directory { get; set; } = new List<T>();

        public IEnumerable<T> Items => Metadata.Count > 0 ? Metadata : Directory;
    }
}
