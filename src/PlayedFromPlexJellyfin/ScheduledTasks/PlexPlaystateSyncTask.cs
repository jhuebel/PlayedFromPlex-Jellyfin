using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;
using PlayedFromPlexJellyfin.Sync;

namespace PlayedFromPlexJellyfin.ScheduledTasks
{
    public class PlexPlaystateSyncTask : IScheduledTask
    {
        private readonly SyncEngine _syncEngine;

        public PlexPlaystateSyncTask(
            ILibraryManager libraryManager,
            IUserManager userManager,
            IUserDataManager userDataManager,
            ILoggerFactory loggerFactory)
        {
            _syncEngine = new SyncEngine(libraryManager, userManager, userDataManager, loggerFactory.CreateLogger<PlexPlaystateSyncTask>());
        }

        public string Key => "PlayedFromPlexJellyfinSyncTask";

        public string Name => "Sync played status from Plex";

        public string Description =>
            "Imports played/unplayed status, play counts, and resume positions from Plex for mapped users.";

        public string Category => "Played From Plex (Jellyfin)";

        public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
        {
            var config = Plugin.Instance.PluginConfiguration;
            var result = await _syncEngine.RunSyncAsync(config, cancellationToken, progress).ConfigureAwait(false);

            config.LastSuccessfulSyncUtc = DateTimeOffset.UtcNow;
            config.LastSyncSummary = result.Summarize();
            Plugin.Instance.SaveConfiguration();
        }

        public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => new[]
        {
            new TaskTriggerInfo
            {
                Type = TaskTriggerInfoType.IntervalTrigger,
                IntervalTicks = TimeSpan.FromHours(6).Ticks
            }
        };
    }
}
