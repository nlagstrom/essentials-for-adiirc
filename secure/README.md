# Essentials 0.9.1 · PM3 experimental preview

An optional build of Essentials for AdiIRC on Windows x64. PM3 replaces the previous test protocol. Both peers need this version. No group encryption. The standard 0.9.0 beta in the repository root does not support PM3.

**Test data only. This unsigned preview has not had an independent security audit.** Messages typed in the normal IRC input, Workspace, IRCv3 replies and other windows are ordinary IRC messages. Never paste secrets into them.

## Install

1. Close AdiIRC. Back up your existing Essentials.dll and any existing Plugins/Essentials/libsodium.dll. Keep the two files from the same package together.
2. Extract the archive. Merge its Plugins directory into the profile containing config.ini. Check these paths.
   - Plugins/Essentials.dll
   - Plugins/Essentials/libsodium.dll
3. Start AdiIRC. Load Essentials.dll once via /plugins if necessary. Do not load libsodium.dll as a plugin.
4. To roll back, close the client, restore your previous files and restart it. Settings are retained.

## Test a PM

1. Connect to the same IRC network using TLS. In a PM with each other, both run /ess and open the test chat on Overview. Check the exact nickname, including case, and network.
2. One person selects **Invite**. The other accepts only an expected invitation. Both windows must already be open. Simultaneous invites require closing both windows and restarting.
3. Call the other person using an independently known number. Read back all eight fingerprint groups in order. **Close immediately if there is any difference.** Neither side should confirm without checking. The confirmation shows a peer running the protocol has responded, not that a human actually checked the fingerprint.
4. Both click **Entire code matches**. Wait for the input to unlock. Only the separate PM3 window encrypts. Test a short message in both directions. Limit 180 UTF-8 bytes per message.
5. Close both windows to end the test. Pair again on changes of nickname, reconnect or timeout. Setup times out after five minutes. Once paired, the window closes after 15 minutes without local input. A remote close does not notify the other side.

## What this protects

The preview uses libsodium crypto_kx to derive directional session keys from fresh X25519 keys and crypto_secretbox_easy with random 24-byte nonces. The 128-bit displayed fingerprint is a truncated SHA-256 digest of the protocol label and ordered public keys. Each client sends an authenticated confirmation after the local comparison. Confirmation and data have separate type prefixes inside the encrypted envelope. Repeated nonces are rejected within the session. Restart before 10,000 received frames.

No stored identity, automatic identity continuity, per-message ratchet, offline mailbox, delivery receipt, guaranteed ordering or recovery after a session key compromise. Nicknames are not proof of identity. Verify every new session. The server sees nicknames, timing, sizes, public keys and ciphertext. IRC clients, loggers and bouncers may retain those frames. Plaintext is visible on the endpoints and may remain in process memory, clipboard history or screenshots. Closing is not a secure memory wipe. Other plugins or a compromised endpoint may expose text. The standard privacy notice applies to non-PM3 features.

## Build and test

Use Windows x64, .NET Framework 4.8, Windows WinMetadata, your own AdiIRCAPIv2.dll and the pinned Windows x64 libsodium.dll from NuGet libsodium 1.0.23. Run Build.ps1 with -Api and -Sodium pointing at those files. The script runs offline tests. It does not connect to IRC. Include the ISC notice when redistributing libsodium. The Essentials source is MIT licensed.

Live integration used two separate AdiIRC processes (4.4 and 4.5 beta) on irc.ergo.chat over TLS, with a test harness driving the plugin and comparing the fingerprints locally. Checks covered setup, blocking before mutual confirmation, a 180-byte payload and a Unicode reply. These checks do not constitute a protocol audit or a test of every network or UI interaction.
