# Potato Mode checkpoint — 2026-12-05

Branch feature/potato-mode, based on local main 0ecadc4. Separate worktree.
No stable profile, public feed, main branch or relay changes.

## Implementation
F8 > Settings > Potato Mode. Off by default; preference saved through BepInEx config.
URP render scale capped at 0.5, shadow distance 0, MSAA 1 sample; active URP cameras have shadows, postprocessing and antialiasing disabled.
Global LOD bias capped at 0.45, mip limit at least 1, anisotropic filtering and realtime reflection probe updates disabled. Built-in pipeline fallback disables shadows and MSAA.
Readback verified per setting, warnings isolated. First baseline retained until successfully restored. Scene transitions and two-second throttled polling handle new cameras and settings resets. Destroyed objects pruned.
No modifications to simulation, colliders, snow geometry, multiplayer or map content; no arbitrary object disabling or forced camera clipping. Renderer features such as SSAO, foliage and particles not independently modified. Some game shaders may ignore global settings.

## Evidence
Interop inspection confirmed URP asset and camera property wrappers exist. Initial build caught ambiguous ShadowQuality enum, fixed.
Release build succeeds, 0 warnings / 0 errors. 51/51 managed checks (11 new graphics tests), 6 Python unit tests, 28 support checks passed with isolated test home. Initial Python test invocation lacked required launcher environment variables, corrected.
DLL: client-src/bin/Release/net6.0/JibbersModMenu.dll.
No live installation or launch: another Jibbers MoveSet runtime was running. No FPS/visual claims, no low-end hardware test. Runtime setter behavior, config persistence, menu interaction and map transition restoration require validation.

## Test procedure
Use an isolated copy of the current runtime and the compiled plugin. Launch a map and capture baseline FPS/frame times with the same camera location. F8 > Settings > Potato Mode; inspect POTATO_APPLIED/POTATO_UNAVAILABLE and FPS after warmup. Close menu and ride; verify snow, rails, riders, UI, night lighting and multiplayer. Toggle off, compare visuals and confirm POTATO_RESTORED. Repeat across map change and restart, then compare heavy map FPS. No main merge or publication until confirmed.