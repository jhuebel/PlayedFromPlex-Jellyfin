const pluginId = 'b1f8120c-738c-4e0d-a714-38b412c2a2e4';

const PlayedFromPlexJellyfinConfigurationPage = {
    state: { mappings: [], jellyfinUsers: [], plexUsers: [] },

    plexUserOptions: function (selectedId) {
        let html = '<option value="">-- select Plex user --</option>';
        PlayedFromPlexJellyfinConfigurationPage.state.plexUsers.forEach(function (u) {
            const tag = u.IsHomeUser ? ' (Home user)' : (u.IsFriend ? ' (Friend)' : '');
            html += '<option value="' + u.Id + '"' + (u.Id === selectedId ? ' selected' : '') + '>' +
                u.Username + tag + '</option>';
        });
        return html;
    },

    jellyfinUserOptions: function (selectedId) {
        let html = '<option value="">-- select Jellyfin user --</option>';
        PlayedFromPlexJellyfinConfigurationPage.state.jellyfinUsers.forEach(function (u) {
            html += '<option value="' + u.Id + '"' + (u.Id === selectedId ? ' selected' : '') + '>' + u.Name + '</option>';
        });
        return html;
    },

    // Only ever called once, at initial page load, to seed rows from the saved configuration.
    // After that, rows are appended/removed directly (see appendMappingRow) so an
    // already-rendered row's live DOM selection is never clobbered by a rebuild.
    renderMappings: function (view) {
        const container = view.querySelector('#mappingsContainer');
        container.innerHTML = '';
        PlayedFromPlexJellyfinConfigurationPage.state.mappings.forEach(function (mapping) {
            PlayedFromPlexJellyfinConfigurationPage.appendMappingRow(view, mapping);
        });
    },

    // Deliberately compact: no per-row "Plex user:"/"Jellyfin user:" labels (the header row in
    // configPage.html covers that once) and an icon-only remove button, so a long mapping list
    // stays one line per row instead of wrapping into 3+ lines each.
    appendMappingRow: function (view, mapping) {
        const container = view.querySelector('#mappingsContainer');
        const html = '<div class="mappingRow" style="display:flex;align-items:center;gap:0.75em;' +
            'padding:0.3em 0;border-bottom:1px solid rgba(255,255,255,0.07);flex-wrap:nowrap;">' +
            '<div style="flex:1;min-width:0;">' +
            '<select is="emby-select" class="selectPlexUser" aria-label="Plex user">' +
            PlayedFromPlexJellyfinConfigurationPage.plexUserOptions(mapping.PlexUserId) + '</select></div>' +
            '<div style="flex:1;min-width:0;">' +
            '<select is="emby-select" class="selectJellyfinUser" aria-label="Jellyfin user">' +
            PlayedFromPlexJellyfinConfigurationPage.jellyfinUserOptions(mapping.JellyfinUserId) + '</select></div>' +
            '<div style="width:32px;flex-shrink:0;">' +
            '<button is="emby-button" type="button" class="btnRemoveMapping" title="Remove mapping" ' +
            'style="min-width:auto;padding:0.2em 0.5em;">&#10005;</button></div>' +
            '</div>';

        container.insertAdjacentHTML('beforeend', html);
        const row = container.lastElementChild;
        row.querySelector('.btnRemoveMapping').addEventListener('click', function () {
            row.remove();
        });
    },

    // Refreshes the option list in every already-rendered Plex-user select (e.g. after Test
    // Connection re-fetches the Plex user list) while preserving each row's current selection,
    // instead of rebuilding rows from scratch.
    refreshPlexUserSelectOptions: function (view) {
        view.querySelectorAll('.selectPlexUser').forEach(function (select) {
            const current = select.value;
            select.innerHTML = PlayedFromPlexJellyfinConfigurationPage.plexUserOptions(current);
            select.value = current;
        });
    },

    collectMappingsFromDom: function (view) {
        const rows = view.querySelectorAll('.mappingRow');
        const mappings = [];

        rows.forEach(function (row) {
            const plexId = row.querySelector('.selectPlexUser').value;
            const jellyfinId = row.querySelector('.selectJellyfinUser').value;
            if (!plexId || !jellyfinId) {
                return;
            }

            const plexUser = PlayedFromPlexJellyfinConfigurationPage.state.plexUsers.filter(function (u) { return u.Id === plexId; })[0];
            const jellyfinUser = PlayedFromPlexJellyfinConfigurationPage.state.jellyfinUsers.filter(function (u) { return u.Id === jellyfinId; })[0];

            mappings.push({
                PlexUserId: plexId,
                PlexUsername: plexUser ? plexUser.Username : '',
                IsHomeUser: plexUser ? plexUser.IsHomeUser : false,
                IsFriend: plexUser ? plexUser.IsFriend : false,
                JellyfinUserId: jellyfinId,
                JellyfinUserName: jellyfinUser ? jellyfinUser.Name : ''
            });
        });

        return mappings;
    },

    // Passes the currently-entered server URL/token explicitly rather than relying on the saved
    // plugin configuration, since the user may not have clicked Save yet. Note this only updates
    // state.plexUsers - it does not touch already-rendered rows. Callers decide whether to build
    // fresh rows (initial load) or just refresh option lists in-place
    // (refreshPlexUserSelectOptions), so an in-progress selection is never lost.
    loadPlexUsers: function (view) {
        const serverUrl = view.querySelector('#txtServerUrl').value;
        const token = view.querySelector('#txtToken').value;

        if (!serverUrl || !token) {
            PlayedFromPlexJellyfinConfigurationPage.state.plexUsers = [];
            return Promise.resolve();
        }

        return ApiClient.fetch({
            type: 'GET',
            url: ApiClient.getUrl('PlayedFromPlexJellyfin/PlexUsers', { ServerUrl: serverUrl, Token: token }),
            dataType: 'json'
        }).then(function (users) {
            PlayedFromPlexJellyfinConfigurationPage.state.plexUsers = users || [];
        }).catch(function (err) {
            PlayedFromPlexJellyfinConfigurationPage.state.plexUsers = [];
            const resultEl = view.querySelector('#testConnectionResult');
            if (resultEl) {
                resultEl.textContent = 'Could not load Plex users: ' +
                    (err && err.message ? err.message : 'check the server URL/token and try Test Connection again.');
            }
        });
    },

    loadStatus: function (view) {
        ApiClient.fetch({
            type: 'GET',
            url: ApiClient.getUrl('PlayedFromPlexJellyfin/Status'),
            dataType: 'json'
        }).then(function (status) {
            const el = view.querySelector('#syncStatus');
            if (status && status.LastSuccessfulSyncUtc) {
                el.textContent = 'Last sync: ' + new Date(status.LastSuccessfulSyncUtc).toLocaleString() +
                    ' — ' + status.LastSyncSummary;
            } else {
                el.textContent = 'No sync has run yet.';
            }
        });
    },

    loadConfiguration: function (view) {
        Dashboard.showLoadingMsg();

        ApiClient.getPluginConfiguration(pluginId).then(function (config) {
            view.querySelector('#txtServerUrl').value = config.PlexServerUrl || '';
            view.querySelector('#txtToken').value = config.PlexToken || '';
            view.querySelector('#chkSyncResumePosition').checked = config.SyncResumePosition !== false;
            view.querySelector('#chkSyncPlayCount').checked = config.SyncPlayCount !== false;
            view.querySelector('#chkOverwriteUnwatched').checked = !!config.OverwriteUnwatchedOnJellyfin;
            view.querySelector('#chkTitleYearFallback').checked = config.UseTitleYearFallbackMatch !== false;
            PlayedFromPlexJellyfinConfigurationPage.state.mappings = config.UserMappings || [];

            ApiClient.getUsers().then(function (users) {
                PlayedFromPlexJellyfinConfigurationPage.state.jellyfinUsers = users;
                return PlayedFromPlexJellyfinConfigurationPage.loadPlexUsers(view);
            }).then(function () {
                PlayedFromPlexJellyfinConfigurationPage.renderMappings(view);
                PlayedFromPlexJellyfinConfigurationPage.loadStatus(view);
                Dashboard.hideLoadingMsg();
            });
        });
    },

    save: function (view) {
        Dashboard.showLoadingMsg();

        return ApiClient.getPluginConfiguration(pluginId).then(function (config) {
            config.PlexServerUrl = view.querySelector('#txtServerUrl').value;
            config.PlexToken = view.querySelector('#txtToken').value;
            config.SyncResumePosition = view.querySelector('#chkSyncResumePosition').checked;
            config.SyncPlayCount = view.querySelector('#chkSyncPlayCount').checked;
            config.OverwriteUnwatchedOnJellyfin = view.querySelector('#chkOverwriteUnwatched').checked;
            config.UseTitleYearFallbackMatch = view.querySelector('#chkTitleYearFallback').checked;
            config.UserMappings = PlayedFromPlexJellyfinConfigurationPage.collectMappingsFromDom(view);

            return ApiClient.updatePluginConfiguration(pluginId, config).then(function (result) {
                Dashboard.hideLoadingMsg();
                Dashboard.processPluginConfigurationUpdateResult(result);
            });
        });
    },

    testConnection: function (view) {
        const resultEl = view.querySelector('#testConnectionResult');
        resultEl.textContent = 'Testing...';

        ApiClient.fetch({
            type: 'POST',
            url: ApiClient.getUrl('PlayedFromPlexJellyfin/TestConnection'),
            data: JSON.stringify({
                ServerUrl: view.querySelector('#txtServerUrl').value,
                Token: view.querySelector('#txtToken').value
            }),
            contentType: 'application/json',
            dataType: 'json'
        }).then(function (result) {
            if (result.Success) {
                resultEl.textContent = 'Connected to Plex server (version ' + result.Version + ').';
                PlayedFromPlexJellyfinConfigurationPage.loadPlexUsers(view).then(function () {
                    PlayedFromPlexJellyfinConfigurationPage.refreshPlexUserSelectOptions(view);
                });
            } else {
                resultEl.textContent = 'Connection failed: ' + result.Error;
            }
        }).catch(function () {
            resultEl.textContent = 'Connection failed.';
        });
    },

    syncNow: function (view) {
        const btn = view.querySelector('#btnSyncNow');
        const resultEl = view.querySelector('#syncNowResult');
        btn.disabled = true;
        resultEl.textContent = 'Syncing...';

        ApiClient.fetch({
            type: 'POST',
            url: ApiClient.getUrl('PlayedFromPlexJellyfin/SyncNow'),
            dataType: 'json'
        }).then(function (result) {
            resultEl.textContent = result.Summary +
                (result.Warnings && result.Warnings.length ? ' — Warnings: ' + result.Warnings.join('; ') : '');
            btn.disabled = false;
            PlayedFromPlexJellyfinConfigurationPage.loadStatus(view);
        }).catch(function () {
            resultEl.textContent = 'Sync failed.';
            btn.disabled = false;
        });
    }
};

export default function (view) {
    view.querySelector('#playedFromPlexJellyfinConfigurationForm').addEventListener('submit', function (e) {
        e.preventDefault();
        PlayedFromPlexJellyfinConfigurationPage.save(view);
        return false;
    });

    view.querySelector('#btnTestConnection').addEventListener('click', function () {
        PlayedFromPlexJellyfinConfigurationPage.testConnection(view);
    });

    view.querySelector('#btnAddMapping').addEventListener('click', function () {
        PlayedFromPlexJellyfinConfigurationPage.appendMappingRow(view, { PlexUserId: '', JellyfinUserId: '' });
    });

    view.querySelector('#btnSyncNow').addEventListener('click', function () {
        PlayedFromPlexJellyfinConfigurationPage.syncNow(view);
    });

    view.addEventListener('viewshow', function () {
        PlayedFromPlexJellyfinConfigurationPage.loadConfiguration(view);
    });
}
