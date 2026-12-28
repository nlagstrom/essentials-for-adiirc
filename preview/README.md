# Essentials 0.9.5 · PM4 and EC4 preview

An unsigned, experimental Windows x64 build for AdiIRC. **Test data only. This protocol has not been independently reviewed.** This package replaces the regular plugin. Everyone needs the same build. No interoperability with PM3 or other encryption plugins. [Svenska](START-SV.txt)

## Installation

Close AdiIRC and back up your current DLLs. Extract the archive and merge its Plugins folder into the profile containing config.ini. Keep Plugins/Essentials.dll and Plugins/Essentials/libsodium.dll in those locations. Load only Essentials.dll with /plugins. For rollback, close AdiIRC and restore the old files. Settings and identity files remain on disk.

## One-to-one messages

1. Connect over TLS. From a PM with each other, both run /ess and open the test chat. Check network and exact nickname. Only one person clicks Invite. Accept only expected invitations.
2. Compare all eight fingerprint groups over an independent channel such as a call to a known number. Close immediately if they differ. Investigate unexpected identity changes before accepting a replacement. Verify every new session, including previously known identities.
3. Both confirm. Only the dedicated PM4 input encrypts. Maximum 900 UTF-8 bytes. Wait for the client receipt before sending again. A receipt means the peer software reported reassembly, not that anyone read it.
4. Setup expires after five minutes. After 15 minutes without local activity the PM closes. Closing one endpoint does not notify the other. Start fresh after disconnection or nickname changes.

## Small channels

1. Join the same TLS channel. Use a short #name with ASCII letters, digits, dot, underscore or dash. The preview supports 2–6 people total with compatible nicks, including you. Unverified members, including bots, block local setup.
2. Run /essc from the channel or select EC4 in /ess. Choose a missing participant and establish PM4 as above. Everyone must pair with everyone else. Keep all PM4 windows open.
3. Run /essc again and check the displayed roster together. All participants should have EC4 open before sending. Write only in the EC4 window. Limit 320 UTF-8 bytes. Ordinary PMs, channel inputs, Workspace and IRCv3 actions are still ordinary IRC traffic.
4. After a membership change the window stops sending once the change is detected. Close all EC4 windows, check the new roster, verify new pairs and reopen EC4. Previously sent data and messages already queued by IRC cannot be recalled.

## Design and limitations

- PM4 uses libsodium crypto_kx with fresh X25519 keys, Ed25519 signatures for identity continuity and crypto_secretbox_easy with random 24-byte nonces. Each direction has its own key. The 128-bit comparison value includes the ephemeral exchange fingerprint and the ordered signing identities. The peer sends an encrypted confirmation. It does not prove a human compared the numbers.
- DPAPI protects a signing seed per network label and saved peer public keys per network label and nickname for the current Windows user. Files in Plugins/Essentials end in .dpapi and are excluded from preference backups. Deleting a seed changes your identity. Removing a peer record resets continuity. Network labels and nicknames can be reused. Files and nicknames alone are not proof of a person’s identity. A pairing peer can learn the persistent public identity during setup, before manual confirmation.
- EC4 is pairwise encryption carried by channel PRIVMSGs. Each recipient gets a separately encrypted copy, scoped to a digest of the channel name and sorted nicknames. No shared channel password. This is not MLS. There is no global membership consensus, automatic group rekeying or protection from a member who relays plaintext. Clients rely on their local roster. Compare it independently. The server sees traffic and can split views, delay, reorder or drop messages.
- Longer messages are split into bounded parts. Retained duplicate nonces are rejected, with a 10,000-frame session receive cap. Missing receipts or timeout after 45 seconds do not prove non-delivery. Check before resending. Fan-out increases traffic and may trigger network rate limits. No guaranteed ordering, per-message ratchet, post-compromise recovery or offline delivery.
- Nicknames, channel, message timing, sizes and ciphertext remain visible. AdiIRC can show and log +EK4I, +EK4A, +EP4 and +EC4 frames. Other applications, plugins, screenshots, memory or clipboard history may expose plaintext. No secure deletion guarantee. Do not share profiles or logs. See the standard privacy notice for non-chat features.

## Tests and build

Two independent AdiIRC processes on one Windows machine (4.4 and 4.5 beta) exchanged test data over TLS on irc.ergo.chat. A test harness drove the plugin and compared fingerprints locally. Checks covered 900-byte PM delivery, 320-byte channel delivery, Unicode replies, receipts and a send attempt after a member left. Three participants were simulated offline. Four to six were not tested. No external audit or guarantee of compatibility with other networks.

Run Build.ps1 on Windows x64 with .NET Framework 4.8 and Windows WinMetadata. Supply -Api pointing to your own AdiIRCAPIv2.dll and -Sodium pointing to the pinned Windows x64 libsodium.dll from NuGet libsodium 1.0.23. The script runs offline checks only. Include the ISC notice for libsodium when redistributing. Essentials is MIT licensed.
