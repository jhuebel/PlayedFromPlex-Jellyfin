using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mime;
using System.Threading.Tasks;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PlayedFromPlexJellyfin.PlexClient;
using PlayedFromPlexJellyfin.PlexClient.Models;
using PlayedFromPlexJellyfin.Sync;

namespace PlayedFromPlexJellyfin.Api
{
    [ApiController]
    [Authorize(Policy = Policies.RequiresElevation)]
    [Route("[controller]")]
    [Produces(MediaTypeNames.Application.Json)]
    public class PlayedFromPlexJellyfinController : ControllerBase
    {
        private readonly ILibraryManager _libraryManager;
        private readonly IUserManager _userManager;
        private readonly IUserDataManager _userDataManager;
        private readonly ILogger<PlayedFromPlexJellyfinController> _logger;

        public PlayedFromPlexJellyfinController(
            ILibraryManager libraryManager,
            IUserManager userManager,
            IUserDataManager userDataManager,
            ILoggerFactory loggerFactory)
        {
            _libraryManager = libraryManager;
            _userManager = userManager;
            _userDataManager = userDataManager;
            _logger = loggerFactory.CreateLogger<PlayedFromPlexJellyfinController>();
        }

        /// <summary>
        /// Tests connectivity to a Plex Media Server with the given URL and token.
        /// </summary>
        /// <param name="request">The server URL and token to test.</param>
        /// <response code="200">Connection test result.</response>
        /// <returns>A <see cref="TestConnectionResult"/>.</returns>
        [HttpPost("TestConnection")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<ActionResult<TestConnectionResult>> TestConnection([FromBody] TestConnectionRequest request)
        {
            var client = new PlexServerClient(request.ServerUrl, request.Token, _logger);

            try
            {
                var (_, version) = await client.TestConnectionAsync(HttpContext.RequestAborted).ConfigureAwait(false);
                return new TestConnectionResult
                {
                    Success = true,
                    ServerName = request.ServerUrl,
                    Version = version
                };
            }
            catch (PlexClientException ex)
            {
                return new TestConnectionResult
                {
                    Success = false,
                    Error = ex.Message
                };
            }
        }

        /// <summary>
        /// Lists the Plex users (owner, Home/managed users, and friends) available to the given
        /// server URL and token, for populating the user-mapping dropdowns.
        /// </summary>
        /// <param name="serverUrl">The Plex server URL. Falls back to the saved configuration when omitted.</param>
        /// <param name="token">The Plex token. Falls back to the saved configuration when omitted.</param>
        /// <response code="200">The list of Plex users.</response>
        /// <returns>A list of <see cref="PlexUserDto"/>.</returns>
        [HttpGet("PlexUsers")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<ActionResult<List<PlexUserDto>>> GetPlexUsers([FromQuery] string serverUrl, [FromQuery] string token)
        {
            var config = Plugin.Instance.PluginConfiguration;
            var effectiveUrl = string.IsNullOrWhiteSpace(serverUrl) ? config.PlexServerUrl : serverUrl;
            var effectiveToken = string.IsNullOrWhiteSpace(token) ? config.PlexToken : token;

            var client = new PlexServerClient(effectiveUrl, effectiveToken, _logger);
            var users = new Dictionary<string, PlexUserDto>();

            try
            {
                var owner = await client.GetAccountInfoAsync(HttpContext.RequestAborted).ConfigureAwait(false);
                users[owner.Id] = ToDto(owner);
            }
            catch (PlexClientException ex)
            {
                return Problem(detail: ex.Message, statusCode: StatusCodes.Status502BadGateway);
            }

            try
            {
                var homeUsers = await client.GetPlexHomeUsersAsync(HttpContext.RequestAborted).ConfigureAwait(false);
                foreach (var homeUser in homeUsers)
                {
                    users[homeUser.Id] = ToDto(homeUser);
                }
            }
            catch (PlexClientException ex)
            {
                _logger.LogWarning("Could not load Plex Home users: {Message}", ex.Message);
            }

            try
            {
                var friends = await client.GetFriendsAsync(HttpContext.RequestAborted).ConfigureAwait(false);
                foreach (var friend in friends)
                {
                    if (!users.ContainsKey(friend.Id))
                    {
                        users[friend.Id] = ToDto(friend);
                    }
                }
            }
            catch (PlexClientException ex)
            {
                _logger.LogWarning("Could not load Plex friends: {Message}", ex.Message);
            }

            return users.Values.ToList();
        }

        /// <summary>
        /// Runs an immediate sync of played status from Plex into Jellyfin for all mapped users.
        /// </summary>
        /// <response code="200">The sync result.</response>
        /// <returns>A <see cref="SyncResultDto"/>.</returns>
        [HttpPost("SyncNow")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<ActionResult<SyncResultDto>> SyncNow()
        {
            var config = Plugin.Instance.PluginConfiguration;
            var engine = new SyncEngine(_libraryManager, _userManager, _userDataManager, _logger);
            var result = await engine.RunSyncAsync(config, HttpContext.RequestAborted).ConfigureAwait(false);

            config.LastSuccessfulSyncUtc = DateTimeOffset.UtcNow;
            config.LastSyncSummary = result.Summarize();
            Plugin.Instance.SaveConfiguration();

            return new SyncResultDto
            {
                MoviesUpdated = result.MoviesUpdated,
                EpisodesUpdated = result.EpisodesUpdated,
                ItemsUnmatched = result.ItemsUnmatched,
                UsersProcessed = result.UsersProcessed,
                Warnings = result.Warnings,
                Summary = result.Summarize()
            };
        }

        /// <summary>
        /// Gets the outcome of the most recent sync.
        /// </summary>
        /// <response code="200">The current sync status.</response>
        /// <returns>A <see cref="StatusDto"/>.</returns>
        [HttpGet("Status")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public ActionResult<StatusDto> GetStatus()
        {
            var config = Plugin.Instance.PluginConfiguration;
            return new StatusDto
            {
                LastSuccessfulSyncUtc = config.LastSuccessfulSyncUtc,
                LastSyncSummary = config.LastSyncSummary
            };
        }

        private static PlexUserDto ToDto(PlexUser user) => new PlexUserDto
        {
            Id = user.Id,
            Username = user.DisplayName,
            IsHomeUser = user.IsHomeUser,
            IsFriend = user.IsFriend
        };
    }
}
