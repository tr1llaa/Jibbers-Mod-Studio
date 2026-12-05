# Warm lighting feature checkpoint — 2026-12-05

Branch feature/warm-lighting, based on origin/main 98bbad5 (v0.4.26).
F8 > Settings > Warm lighting (toggle); F8 > World > Warm lighting and Warmth (%) slider. Default off; strength 65%; local BepInEx preferences.
Native EnvironmentManager Update hook restores owned colors before the native update, then tints its directional light (oao, fallback RenderSettings.sun) and Flat/Trilight ambient colors. Skybox-derived ambient is untouched. No UI tint, postprocessing override, shadow change, or network change. The tracked overlay follows native color changes and does not compound.
Warm RGB multipliers at 100%: 1.045, 0.965, 0.77; ambient strength 55% of direct. These are provisional visual tuning, not measured playtest values. No separately installed official playtest build was identified in inspected Steam library.
Release build: zero warnings/errors. Managed checks: 60/60, including nine new overlay checks. Initial no-restore test run failed due to missing assets; normal restore and test succeeded.
Live validation blocked by running Jibbers process PID 3940 in v047-live-wardrobe. No interruption, live installation, main merge or public update. No additional runtime copy made.
Next: stage isolated runtime, compare identical camera/time screenshots off/on/0/100%, test native day/night and skyboxes, map changes, Potato Mode, config persistence, frame timing and exact restoration. Verify selected light and color in WARM_LIGHTING_APPLIED. If playtest reference becomes available, tune tint or native grade to match.
