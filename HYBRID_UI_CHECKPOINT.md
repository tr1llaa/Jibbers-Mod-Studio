# Hybrid UI checkpoint — 2026-12-05
Status: COMPILES / MANAGED REGRESSIONS PASS / NOT DEPLOYED / NOT VISUALLY VALIDATED.
Branch: feature/hybrid-ui. Main clone and tweak-parity test worktree remain clean.
Initial foundation commit: 9597ec1, based on ed3fd85. Integrated local 4ee9a4c (physics parity) and its v0.4.15 source ancestor 2e23392, retaining the skybox assets that were absent in that source branch.
Design: approved Hybrid, Midnight Purple, balanced density. Native Unity Canvas retained to avoid introducing browser rendering.
## Implemented
- Centered responsive 1220x760 shell, persistent 9-section sidebar, purple/navy theme, dashboard with actual map/session/library status and quick action tiles.
- Physics general and full native tuning inventory: existing 15 groups / 167 fields, existing session presets, scalar drag sliders with value readouts and individual reset, enum/toggle values, existing validation and solo restrictions. Slider writes throttled. Original +/- controls replaced for general physics.
- World page: native normalized time-phase slider and existing day/night controls, real eight-card skybox gallery (stock and seven compressed previews), advanced legacy sky controls including custom PNGs.
- Maps and multiplayer: clearer active/travel or occupancy/join status; original confirmed switch/join actions preserved. No invented latency/server metadata.
- Dedicated Object Studio navigation routes to existing free camera / undo functionality. Existing appearance/content browser and diagnostic actions retained.
- Cursor restore on UI exception, drag cancellation on close/focus loss, resolution recalculation only when resolution changes, physics reset before multiplayer.
## Evidence
- Release dotnet build (BepInExPath=E:/Jibbers-Launcher/profile/runtime/BepInEx): 0 warnings, 0 errors.
- Existing managed regression suite: 40/40 checks passed. Tweak inventory Python unittest: 1 passed (15 groups / 167 fields). These are not UI/runtime tests.
- git diff --cached --check passed after whitespace cleanup.
- Other game running PID 7852 from tweak-parity-test during development; deliberately not terminated, replaced or launched over.
## Remaining
- Create isolated test runtime and verify F8 open/close, rendering, scaling, mouse and keyboard input, all nine sections, slider dragging/reset, phase/sky selection, map/session confirmation and actual multiplayer compatibility.
- Finish mockup fidelity: true map artwork/grid, full rider 3D preview, dedicated detailed server browser, object editor inspector/gizmos, floating quick controls/radial menu, favourites, global search, themes/scale controls and legacy runtime fallback. Existing restart requirements remain unchanged.
- Native time is shown as normalized phase, not a fabricated clock time. Preset names and exact numeric typing are not yet implemented.
- Do not merge, deploy or publish until runtime tests and explicit user approval. This checkpoint is source-only, not a ready release.
