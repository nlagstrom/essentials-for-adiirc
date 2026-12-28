# Essentials for AdiIRC

**Optional [PM4 and EC4 preview](preview/README.md) · [Download Essentials 0.9.5](https://github.com/nlagstrom/essentials-for-adiirc/releases/tag/v0.9.5-preview) · [Svenska](preview/START-SV.txt)**

Encrypted PMs and small channels for testing. All participants need the same preview. Open /ess from a PM or /essc from a channel. Experimental, unsigned, no independent security audit. For non-sensitive test data only. The regular beta below remains available.

Independent Windows x64 add-on for AdiIRC. This repository contains the public 0.9.0 beta. The dashboard brings together cross-window search, session bookmarks, channel activity, watch words, favorites, draft previews and keyboard navigation.

[Official download page](https://essentials-for-adiirc.realtick32.chatgpt.site) · [Download the beta](docs/Essentials-0.9.0-beta-x64.zip) · [SHA-256](docs/SHA256SUMS.txt) · [Installation in five languages](INSTALL.txt) · [Privacy](PRIVACY.md)

![Dashboard with sample activity](docs/overview-1.png)

Run /ess to open the dashboard or /essp to search actions. Choose Svenska, English, Deutsch, Español or Français in Settings and reopen the dashboard. The plugin does not change the language of AdiIRC.

## Workspace · /essw

Filter open channels and PMs by network, name or unread count. Double-click to open a window. Plaintext draft fills an empty input without sending. Right-click a conversation to mute Essentials notifications for this session. With server message IDs, the menu also offers replies and reactions to the last five tagged messages. Check sender, time and destination before confirming. This requires TLS, message tags and compatible clients. Ordinary IRC replies are readable by the server.

Reminders run only while the plugin is loaded. Completed reminders stay in Workspace until removed. Alerts respect quiet mode. Choose a color preset here or edit the palette in Color Studio. Backups use Windows DPAPI for the current account and PC. Restore takes effect on the next plugin load. Back up before replacing preferences.

## Build and test

On Windows x64 with .NET Framework 4.8 and Windows WinMetadata, run Build.ps1 with the -Api argument pointing to your own copy of AdiIRCAPIv2.dll. The script compiles src/Essentials.cs and runs the offline checks in tests/Checks.cs. Build artifacts stay under build/. The AdiIRC executable and proprietary API are not distributed.

## Updates

Settings > Updates accepts a trusted GitHub owner/repository. The daily check is optional and disabled by default. It checks at startup and once per 24 hours while running. Only a stable release whose latest-release redirect contains a tag formatted vX.Y.Z is recognized. No binary or script is fetched or executed. A release marked as a prerelease is not a stable update. No project is preconfigured.

## Status

Unsigned test release. No encrypted messaging in this public build. See [testing](TESTING.md), [known limitations](PRIVACY.md) and [release notes](CHANGELOG.md). AdiIRC and Spotify are separate products. No affiliation or endorsement is implied. The plugin and its source are distributed under the [MIT License](LICENSE). Third-party products and trademarks remain the property of their respective owners.





