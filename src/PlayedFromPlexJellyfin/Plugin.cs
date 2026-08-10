using System;
using System.Collections.Generic;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using PlayedFromPlexJellyfin.Configuration;

namespace PlayedFromPlexJellyfin
{
    // Unlike Emby's SDK, Jellyfin has no IHasThumbImage interface - the plugin icon is served
    // straight from disk via meta.json's "imagePath" (see PluginsController.GetPluginImage), so
    // thumb.png just needs to sit next to the built DLL rather than being an embedded resource.
    public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
    {
        // Fixed identity for this plugin's configuration storage. Must never change across versions.
        private readonly Guid _id = new Guid("b1f8120c-738c-4e0d-a714-38b412c2a2e4");

        public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
            : base(applicationPaths, xmlSerializer)
        {
            Instance = this;
        }

        public static Plugin Instance { get; private set; }

        public override string Name => "Played From Plex (Jellyfin)";

        public override Guid Id => _id;

        public override string Description =>
            "One-way sync of played status, resume position, and play counts from a Plex Media Server into Jellyfin.";

        public PluginConfiguration PluginConfiguration => Configuration;

        public IEnumerable<PluginPageInfo> GetPages()
        {
            return new[]
            {
                new PluginPageInfo
                {
                    Name = "playedfromplexjellyfin",
                    EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html"
                },
                new PluginPageInfo
                {
                    // Referenced by the html page's data-controller="__plugin/playedfromplexjellyfinjs".
                    // Not a navigable page itself, just a fetchable ES module controller.
                    Name = "playedfromplexjellyfinjs",
                    EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.js"
                }
            };
        }
    }
}
