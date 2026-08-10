using System;
using System.Collections.Generic;

namespace PlayedFromPlexJellyfin.Sync
{
    public class SyncResult
    {
        public int MoviesUpdated { get; set; }

        public int EpisodesUpdated { get; set; }

        public int ItemsUnmatched { get; set; }

        public int UsersProcessed { get; set; }

        public List<string> Warnings { get; set; } = new List<string>();

        public DateTimeOffset CompletedAtUtc { get; set; } = DateTimeOffset.UtcNow;

        public string Summarize() =>
            $"{MoviesUpdated} movies, {EpisodesUpdated} episodes updated ({ItemsUnmatched} unmatched, {UsersProcessed} users processed)";
    }
}
