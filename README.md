# Jibbers Mod Studio — v0.4.16 release source

This snapshot documents the public v0.4.16 release of the community-developed Jibbers Mod Studio. It is separate from the evolving main development branch.

- client-src: C# in-game menu, cosmetics, multiplayer rendering, physics tweaks, day/night and offline object placement.
- jibbers-hub: Python launcher, mod.io downloads, profile and map management, multiplayer session browser.
- relay: Python multiplayer relay and protocol regression tests.
- tests: standalone managed protocol and asset-cache regression checks.
- bootstrap.pyw, release-config.json, dependencies.json and the map conversion scripts: launcher startup, signed update validation and dependency metadata.

The source is available for inspection. No original Jibbers binaries or assets, generated interop assemblies, downloaded mods, personal profiles, access tickets, or private signing keys are included. The public relay certificate and public release-verification key are intentionally included; they are not private credentials. Third-party terms and notices remain in the included files. No new license for project-owned code is asserted by this snapshot.

## Build the plugin

Use Windows, the .NET 6 SDK and a compatible legitimate Jibbers Steam Demo installation. Install the released Mod Studio, launch the game once to generate BepInEx 6 IL2CPP interop assemblies, then close it. Set the BepInExPath MSBuild property to the generated BepInEx directory in your own Mod Studio profile:

    dotnet build client-src/JibbersMenu.csproj -c Release -p:BepInExPath="C:/path/to/profile/runtime/BepInEx"

The output is client-src/bin/Release/net6.0/JibbersModMenu.dll. The released launcher contains the Python runtime and bundled dependencies; this source snapshot does not redistribute those binaries. Dependency versions and hashes are in dependencies.json, and third-party notices are retained. Bootstrap startup and package self-test require the released portable runtime layout.

## Protocol tests

From the source root:

    dotnet run --project tests/test.csproj -c Release
    cd relay
    python -m unittest test_manifest_cache test_multiplayer_soak test_room test_multimap test_visual_sync test_independent test_appearance_channel test_no_code test_sport_mesh

The managed tests generate binary fixtures consumed by the relay tests. The tests use synthetic riders and loopback sockets, not the production relay. Relay hosting requires owner-managed TLS certificate/key and local configuration; production secrets are never shipped. Do not point local experiments at the production service.

## Correspondence with the release

This snapshot extends the v0.4.15 release source with the actual v0.4.16 diagnostics changes. The relay is unchanged. The project file has a configurable local dependency path; personal example paths in the legacy conversion scripts and matching patch table were normalized consistently. This is a source snapshot, not a claim of bit-for-bit reproducibility across build environments. The release uses signed updates; a private signing key is not needed to inspect or compile the source.

The v0.4.16 build includes staged avatar reconstruction and experimental native ski/board mesh transfer. Real mixed-sport visuals and performance require gameplay validation.

Official community release: https://github.com/tr1llaa/Jibbers-Mod-Studio/releases/tag/v0.4.16

## Diagnostics update

The launcher now reports stable support codes, incident IDs, operation names, version, recovery steps and sanitized tracebacks. Settings provides last-error history and diagnostic export. Reports remain local until shared; review before sharing. The menu health check observes explicit plugin load errors. The full installer includes a repaired bootstrap; existing app-only updaters do not replace it. The startup-repair directory contains the manual repair source. The 26 diagnostic regression checks require the installed portable Python dependencies and an isolated temporary JIBBERS_STUDIO_HOME; do not run them against a real user profile.
