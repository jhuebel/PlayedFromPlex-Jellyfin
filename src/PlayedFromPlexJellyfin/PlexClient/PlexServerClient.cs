using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;
using PlayedFromPlexJellyfin.PlexClient.Models;

namespace PlayedFromPlexJellyfin.PlexClient
{
    // Talks to a Plex Media Server (movies/shows/episodes) and to plex.tv's account API
    // (users, Home-user and friend token resolution). Uses its own HttpClient rather than
    // Jellyfin's IHttpClientFactory abstraction, and Accept: application/json throughout so
    // Plex responds in JSON, not XML (a few older v1 endpoints ignore this and return XML anyway).
    public class PlexServerClient
    {
        private const string PlexTvBaseUrl = "https://plex.tv";

        // Fixed identifier for this plugin as a Plex "client". plex.tv's v2 API (e.g.
        // /api/v2/home/users) rejects requests missing this header entirely. Distinct from
        // PlayedFromPlex's (the Emby-targeting sibling plugin) identifier, so plex.tv's
        // account "Devices" list can tell the two plugins apart.
        private const string ClientIdentifier = "1f964f0b-848b-47d1-87bd-364316394024";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = false
        };

        private readonly string _baseUrl;
        private readonly string _token;
        private readonly ILogger _logger;
        private readonly HttpClient _httpClient;

        public PlexServerClient(string baseUrl, string token, ILogger logger)
            : this(baseUrl, token, logger, new HttpClient { Timeout = TimeSpan.FromSeconds(30) })
        {
        }

        internal PlexServerClient(string baseUrl, string token, ILogger logger, HttpClient httpClient)
        {
            _baseUrl = (baseUrl ?? string.Empty).TrimEnd('/');
            _token = token ?? string.Empty;
            _logger = logger;
            _httpClient = httpClient;
        }

        public async Task<(string MachineIdentifier, string Version)> TestConnectionAsync(CancellationToken cancellationToken)
        {
            var container = await GetAsync<PlexMediaContainer<PlexMetadata>>(_baseUrl, "/identity", _token, cancellationToken)
                .ConfigureAwait(false);
            return (container.MediaContainer.MachineIdentifier, container.MediaContainer.Version);
        }

        public async Task<PlexUser> GetAccountInfoAsync(CancellationToken cancellationToken)
        {
            using var doc = await GetJsonDocumentAsync(PlexTvBaseUrl, "/api/v2/user", _token, cancellationToken).ConfigureAwait(false);
            return ParseUser(doc.RootElement, isHomeUser: false);
        }

        public async Task<IReadOnlyList<PlexUser>> GetPlexHomeUsersAsync(CancellationToken cancellationToken)
        {
            using var doc = await GetJsonDocumentAsync(PlexTvBaseUrl, "/api/v2/home/users", _token, cancellationToken).ConfigureAwait(false);
            var result = new List<PlexUser>();

            if (doc.RootElement.TryGetProperty("users", out var usersElement) && usersElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var userElement in usersElement.EnumerateArray())
                {
                    result.Add(ParseUser(userElement, isHomeUser: true));
                }
            }

            return result;
        }

        public async Task<string> SwitchToHomeUserTokenAsync(string ownerToken, string plexUserId, CancellationToken cancellationToken)
        {
            // This lives on plex.tv's older v1 API - the v2 path (/api/v2/home/users/{id}/switch)
            // 404s. It also ignores Accept: application/json and always returns XML, unlike the
            // rest of the v1/v2 endpoints this client otherwise treats as JSON.
            var url = PlexUriBuilder.Build(PlexTvBaseUrl, $"/api/home/users/{plexUserId}/switch", ownerToken);
            using var response = await SendAsync(HttpMethod.Post, url, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            string token = null;
            try
            {
                var doc = XDocument.Parse(body);
                token = (string)doc.Root?.Attribute("authToken") ?? (string)doc.Root?.Attribute("authenticationToken");
            }
            catch (XmlException)
            {
                // fall through to the error below
            }

            if (!string.IsNullOrEmpty(token))
            {
                return token;
            }

            throw new PlexClientException(PlexErrorKind.UnexpectedResponse,
                $"Plex did not return an authToken when switching to Home user {plexUserId}");
        }

        // The token returned by SwitchToHomeUserTokenAsync is a plex.tv *account*-level token -
        // it is NOT accepted directly by a Plex Media Server's own API. To talk to a specific
        // server as that Home user, this account token must be exchanged for a *server-scoped*
        // access token via /api/v2/resources, matched by the server's machineIdentifier (from
        // TestConnectionAsync). Confirmed against a real server: the account token 401s on
        // /library/... calls, while the resource-scoped token from this method succeeds.
        public async Task<string> GetServerAccessTokenAsync(string accountToken, string machineIdentifier, CancellationToken cancellationToken)
        {
            var url = PlexUriBuilder.Build(PlexTvBaseUrl, "/api/v2/resources", accountToken,
                new Dictionary<string, string> { ["includeHttps"] = "1", ["includeRelay"] = "0" });
            using var response = await SendAsync(HttpMethod.Get, url, cancellationToken).ConfigureAwait(false);
            using var doc = await ParseJsonAsync(response, cancellationToken).ConfigureAwait(false);

            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var resource in doc.RootElement.EnumerateArray())
                {
                    var clientId = resource.TryGetProperty("clientIdentifier", out var cidElement) &&
                                   cidElement.ValueKind == JsonValueKind.String
                        ? cidElement.GetString()
                        : null;

                    if (!string.Equals(clientId, machineIdentifier, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (resource.TryGetProperty("accessToken", out var tokenElement) &&
                        tokenElement.ValueKind == JsonValueKind.String)
                    {
                        var token = tokenElement.GetString();
                        if (!string.IsNullOrEmpty(token))
                        {
                            return token;
                        }
                    }
                }
            }

            throw new PlexClientException(PlexErrorKind.UnexpectedResponse,
                $"Plex did not return a server-scoped access token for server {machineIdentifier}");
        }

        // Friends are separate Plex accounts (their own login) that the server owner has shared
        // libraries with - not Home/managed users. /api/users lists everyone connected to the
        // owner's account this way. Like the Home-user switch endpoint, this is plex.tv's older
        // v1 API and returns XML regardless of Accept: application/json.
        public async Task<IReadOnlyList<PlexUser>> GetFriendsAsync(CancellationToken cancellationToken)
        {
            var url = PlexUriBuilder.Build(PlexTvBaseUrl, "/api/users", _token);
            using var response = await SendAsync(HttpMethod.Get, url, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            var result = new List<PlexUser>();
            try
            {
                var doc = XDocument.Parse(body);
                foreach (var userElement in doc.Root?.Elements("User") ?? Enumerable.Empty<XElement>())
                {
                    result.Add(new PlexUser
                    {
                        Id = (string)userElement.Attribute("id") ?? string.Empty,
                        Uuid = (string)userElement.Attribute("uuid") ?? string.Empty,
                        Username = (string)userElement.Attribute("username") ?? string.Empty,
                        Title = (string)userElement.Attribute("title") ?? string.Empty,
                        IsFriend = true
                    });
                }
            }
            catch (XmlException ex)
            {
                throw new PlexClientException(PlexErrorKind.UnexpectedResponse, $"Could not parse Plex friends list: {ex.Message}", ex);
            }

            return result;
        }

        // Unlike Home users, a friend's server-scoped access token can be read directly here -
        // no separate switch/exchange step. The server owner administers these sharing grants,
        // so plex.tv hands back each grant's access token to the owner for exactly this purpose.
        // The response's root children aren't matched by a specific tag name here (mirroring
        // python-plexapi's own parsing), just by whichever ones carry a matching userID.
        public async Task<string> GetFriendAccessTokenAsync(string plexUserId, string machineIdentifier, CancellationToken cancellationToken)
        {
            var url = PlexUriBuilder.Build(PlexTvBaseUrl, $"/api/servers/{machineIdentifier}/shared_servers", _token);
            using var response = await SendAsync(HttpMethod.Get, url, cancellationToken).ConfigureAwait(false);
            var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

            try
            {
                var doc = XDocument.Parse(body);
                foreach (var element in doc.Root?.Elements() ?? Enumerable.Empty<XElement>())
                {
                    if (!string.Equals((string)element.Attribute("userID"), plexUserId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var token = (string)element.Attribute("accessToken");
                    if (!string.IsNullOrEmpty(token))
                    {
                        return token;
                    }
                }
            }
            catch (XmlException ex)
            {
                throw new PlexClientException(PlexErrorKind.UnexpectedResponse, $"Could not parse Plex shared servers response: {ex.Message}", ex);
            }

            throw new PlexClientException(PlexErrorKind.UnexpectedResponse,
                $"No shared-server access token found for Plex user {plexUserId} on server {machineIdentifier}");
        }

        public async Task<IReadOnlyList<PlexLibrarySection>> GetLibrarySectionsAsync(CancellationToken cancellationToken)
        {
            var container = await GetAsync<PlexMediaContainer<PlexLibrarySection>>(_baseUrl, "/library/sections", _token, cancellationToken)
                .ConfigureAwait(false);
            return new List<PlexLibrarySection>(container.MediaContainer.Items);
        }

        public Task<IReadOnlyList<PlexMetadata>> GetAllMoviesAsync(string sectionKey, string token, CancellationToken cancellationToken)
            => GetSectionItemsAsync(sectionKey, "1", token, cancellationToken);

        public Task<IReadOnlyList<PlexMetadata>> GetAllShowsAsync(string sectionKey, string token, CancellationToken cancellationToken)
            => GetSectionItemsAsync(sectionKey, "2", token, cancellationToken);

        public async Task<IReadOnlyList<PlexMetadata>> GetAllEpisodesForShowAsync(string showRatingKey, string token, CancellationToken cancellationToken)
        {
            var container = await GetAsync<PlexMediaContainer<PlexMetadata>>(
                    _baseUrl, $"/library/metadata/{showRatingKey}/allLeaves", token, cancellationToken)
                .ConfigureAwait(false);
            return new List<PlexMetadata>(container.MediaContainer.Items);
        }

        private async Task<IReadOnlyList<PlexMetadata>> GetSectionItemsAsync(
            string sectionKey, string plexType, string token, CancellationToken cancellationToken)
        {
            var url = PlexUriBuilder.Build(_baseUrl, $"/library/sections/{sectionKey}/all", token,
                new Dictionary<string, string> { ["type"] = plexType });
            var container = await GetAsync<PlexMediaContainer<PlexMetadata>>(url, cancellationToken).ConfigureAwait(false);
            return new List<PlexMetadata>(container.MediaContainer.Items);
        }

        private static PlexUser ParseUser(JsonElement element, bool isHomeUser)
        {
            var restricted = GetBool(element, "restricted");
            var admin = GetBool(element, "admin");

            return new PlexUser
            {
                Id = GetString(element, "id"),
                Uuid = GetString(element, "uuid"),
                Username = GetString(element, "username"),
                Title = GetString(element, "title"),
                IsAdmin = admin,
                IsHomeUser = restricted || (isHomeUser && !admin)
            };
        }

        private static string GetString(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var value))
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString() ?? string.Empty;
                }

                if (value.ValueKind == JsonValueKind.Number)
                {
                    return value.GetRawText();
                }
            }

            return string.Empty;
        }

        private static bool GetBool(JsonElement element, string propertyName)
        {
            if (element.TryGetProperty(propertyName, out var value) &&
                (value.ValueKind == JsonValueKind.True || value.ValueKind == JsonValueKind.False))
            {
                return value.GetBoolean();
            }

            return false;
        }

        private Task<T> GetAsync<T>(string baseUrl, string path, string token, CancellationToken cancellationToken)
        {
            var url = PlexUriBuilder.Build(baseUrl, path, token);
            return GetAsync<T>(url, cancellationToken);
        }

        private async Task<T> GetAsync<T>(string url, CancellationToken cancellationToken)
        {
            using var response = await SendAsync(HttpMethod.Get, url, cancellationToken).ConfigureAwait(false);
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            var result = await JsonSerializer.DeserializeAsync<T>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);

            if (result == null)
            {
                throw new PlexClientException(PlexErrorKind.UnexpectedResponse, $"Plex returned an empty response for {url}");
            }

            return result;
        }

        private async Task<JsonDocument> GetJsonDocumentAsync(string baseUrl, string path, string token, CancellationToken cancellationToken)
        {
            var url = PlexUriBuilder.Build(baseUrl, path, token);
            using var response = await SendAsync(HttpMethod.Get, url, cancellationToken).ConfigureAwait(false);
            return await ParseJsonAsync(response, cancellationToken).ConfigureAwait(false);
        }

        private static async Task<JsonDocument> ParseJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            using var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, CancellationToken cancellationToken)
        {
            HttpResponseMessage response;

            try
            {
                using var request = new HttpRequestMessage(method, url);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                // Required by plex.tv's v2 API (e.g. /api/v2/home/users rejects requests
                // missing this with a 400), and good practice for the Plex Media Server API too.
                request.Headers.Add("X-Plex-Client-Identifier", ClientIdentifier);
                request.Headers.Add("X-Plex-Product", "Played From Plex (Jellyfin)");
                request.Headers.Add("X-Plex-Platform", "Jellyfin");
                response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                throw new PlexClientException(PlexErrorKind.Unreachable, $"Could not reach Plex at {url}: {ex.Message}", ex);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                throw new PlexClientException(PlexErrorKind.Unauthorized, "Plex rejected the provided token.");
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                response.Dispose();
                throw new PlexClientException(PlexErrorKind.NotFound, $"Plex resource not found: {url}");
            }

            if (!response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                response.Dispose();
                throw new PlexClientException(PlexErrorKind.UnexpectedResponse,
                    $"Unexpected response ({(int)response.StatusCode}) from Plex: {body}");
            }

            return response;
        }
    }
}
