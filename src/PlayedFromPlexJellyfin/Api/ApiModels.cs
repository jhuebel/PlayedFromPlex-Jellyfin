using System;
using System.Collections.Generic;

namespace PlayedFromPlexJellyfin.Api
{
    public class TestConnectionRequest
    {
        public string ServerUrl { get; set; } = string.Empty;

        public string Token { get; set; } = string.Empty;
    }

    public class TestConnectionResult
    {
        public bool Success { get; set; }

        public string ServerName { get; set; } = string.Empty;

        public string Version { get; set; } = string.Empty;

        public string Error { get; set; } = string.Empty;
    }

    public class PlexUserDto
    {
        public string Id { get; set; } = string.Empty;

        public string Username { get; set; } = string.Empty;

        public bool IsHomeUser { get; set; }

        public bool IsFriend { get; set; }
    }

    public class SyncResultDto
    {
        public int MoviesUpdated { get; set; }

        public int EpisodesUpdated { get; set; }

        public int ItemsUnmatched { get; set; }

        public int UsersProcessed { get; set; }

        public List<string> Warnings { get; set; } = new List<string>();

        public string Summary { get; set; } = string.Empty;
    }

    public class StatusDto
    {
        public DateTimeOffset? LastSuccessfulSyncUtc { get; set; }

        public string LastSyncSummary { get; set; } = string.Empty;
    }
}
