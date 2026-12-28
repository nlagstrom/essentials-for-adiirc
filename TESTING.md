# Test record for 0.8.0 beta

- Windows x64, isolated profiles, no IRC connection. Instrumented builds ran on AdiIRC 4.4 and AdiIRC 4.5 beta x64 .NET 4.8 from the official AdiIRC download page. The API DLLs had identical SHA-256 values.
- Both hosts loaded the public test plugin and registered its toolbar action. All eleven dashboard views were selected in five languages. The localized quick action selected Color Studio in all five cases.
- Compiled the public source with the included build script and tested version parsing, invalid update paths, text handling, five locales and absence of experimental chat types.
- Tested the optional installation helper on a fresh and existing synthetic profile. Reviewed the download archive file list. Checked localized website fields in JavaScript. The website preview uses sample counts.
- Pending before broad distribution: external review, native-speaker review, live client/network tests, high-DPI and keyboard audit, clean Windows-machine test, trusted release channel, and an end-to-end update check after the first stable release. No claim of independent security certification.
