namespace PlayedFromPlexJellyfin.PlexClient.Models
{
    // Represents a Plex account: the server owner, a Home/managed user, or a friend
    // (a separate Plex account the server's libraries have been shared with). Populated
    // by hand from plex.tv's account API (see PlexServerClient) rather than via
    // attribute-driven deserialization, since that API's shape is less stable than the
    // core Plex Media Server library API.
    public class PlexUser
    {
        public string Id { get; set; } = string.Empty;

        public string Uuid { get; set; } = string.Empty;

        public string Username { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        public bool IsHomeUser { get; set; }

        public bool IsFriend { get; set; }

        public bool IsAdmin { get; set; }

        public string DisplayName => string.IsNullOrEmpty(Title) ? Username : Title;
    }
}
