# Privacy and limits

- No telemetry or account login. Optional update checks send a normal HTTPS request to github.com for the repository you enter. GitHub sees your IP and request metadata. Leave the repository blank to avoid these requests. Checks read the latest stable version tag only. Nothing is downloaded for installation or executed.
- Preferences, favorite nicknames, watched phrases, pinned channels and contact notes are stored unencrypted in Plugins/Essentials/preferences.txt. The last backup is preferences.previous. Never store secrets in notes. Removing the plugin does not erase these files.
- Session bookmarks and search results contain message text in memory. Search covers up to 2,000 lines per open window and 250 results. AdiIRC and other plugins may still log messages. Only the separate PM4 and EC4 windows encrypt. See README.md for storage, limits and identity details. Server TLS does not hide messages from the IRC server.
- Optional AWAY sends your idle status to connected networks. Windows notifications and automatic away are off by default for new profiles. Spotify metadata comes from Windows media sessions when requested. System details and song titles only fill a draft. Check the recipient and text before sending.
- Ctrl+Shift+H minimizes windows and mutes Essentials for 30 minutes. This does not lock Windows. Ctrl+Shift+J opens Quick actions, Ctrl+Shift+F searches, Ctrl+Shift+V previews clipboard text. Shortcuts depend on focus and other software.
- Local link checks are heuristic. No links are opened by the checker. A lack of warnings is not a guarantee of safety.
- Tested offline on Windows with AdiIRC 4.4 and a 4.5 x64 beta. Not independently audited. Test in a separate profile before daily use.

- Workspace keeps reminders, favorite presence and up to 200 tagged message references (server, destination, sender, time and message ID) in memory. Replies and reactions are ordinary IRC messages with tags. They are sent only after confirmation and are visible to the server. Mute applies to Essentials alerts only.
- Exported backups and pending restore.ess9 use Windows DPAPI for the current user. This does not encrypt the live preferences file. Backups include contact notes. Keep backups private. Restore replaces preferences on next load.

