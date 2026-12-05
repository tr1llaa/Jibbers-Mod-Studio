# Map loader compatibility checkpoint — 2026-12-05

Branch: fix/map-loader-compatibility, based on integrated main 3d35bdc.
No stable profile, Steam game files, main branch, or release channels modified.

## Changes
- Validate supported single-chunk v0.2 raw uint16 terrain and RGBA32 snow mask lengths, transforms and indexed records.
- Convert to a private v0.5 intermediate. Preserve source bytes, native object IDs, original source hash, spawn records and map metadata. Snow mask uses bottom-up raw Unity layout and existing PNG importer flip.
- Preflight v0.5 render and collision mesh references before conversion or bundle reuse. Do not guess aliases or substitute geometry; keep final build validation.
- JMS-MAP-03: unsupported format/legacy schema; JMS-MAP-04: missing required geometry; JMS-MAP-02 remains multiplayer version mismatch.
- Launcher error text now includes mod ID/name.

## Actual package evidence
- 6489348 crazyKwesiLand (internal name crazyKwesi): v0.2, 67,137,157 bytes, MD5 aec2a25f99cea8fea63977621239707c. Seven conversion stages succeeded; all 11 native objects imported, 4097 resolution terrain verified against source, exact 16,777,216 raw snow-mask bytes verified in final serialized texture. Bundle test-build2/bundles/aec2a25f99ce.
- 6536920 Damuels Fantasy v0.5, mod version 1.1: 132 library meshes, 228 textures. Missing render Models/p9nunud9/mesh at value-1/custom-objects/value-6/parts/value-0; missing collision Models/p9nunud9/c0 at value-1/custom-objects/value-6/colliders/value-0. Same object includes a separate capsule rail collider; this does not establish missing surface geometry. Neither reference or model prefix exists in the package library or seven cached maps. Archive contains only the map. mod.io lists only file 8497714 version 1.1. No reliable reconstruction or substitution; require corrected export/original geometry. Correctly refuses with explicit error before conversion.
- Seven cached v0.5 maps pass preflight. Full Romme Alpin build succeeded: 48 terrain chunks, 30,205 trees, 50 render parts, 54 colliders. Existing warnings for static lifts, ropetow and tbar remain.
- 5 compatibility tests and 28 diagnostic checks passed. Source file immutability checked by synthetic fixtures.
- Initial full build refused E: legacy baseline because stock hash differs; current LocalAppData baseline level3/sharedassets3 hashes match verified stock. Only copied read-only inputs; other base assets carry existing lineage warning.

## Remaining
No in-game visual or physics test: Jibbers is already running in another hybrid-ui test runtime (PID 9480), not interrupted. Do not mark gameplay verified or publish yet. Legacy scope intentionally limited to validated schema; unknown variants refused. Damuels remains blocked on author/source geometry. Test packages and generated assets are local untracked test data, not part of commit.

Live test update: user confirmed crazyKwesiLand worked in isolated runtime; all three installed bundle hashes verified and game started. No claim of exhaustive physics or multiplayer testing.
