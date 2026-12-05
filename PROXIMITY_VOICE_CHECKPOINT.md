# Proximity voice checkpoint — 2026-12-05
## Phase 1 — microphone capability probe (compiled, not runtime validated)
- Branch: feature/proximity-voice; base ed3fd85 (main).
- Worktree: E:\Jibbers-Launcher\release-engineering\proximity-voice-work.
- v047-multiplayer is not a Git repository. The clean jms-main-clone was used.
- Verified Git blob hashes of active Multiplayer.cs and room.py match the baseline.
- Added VoiceProbe.cs and UnityEngine.AudioModule reference.
- Multiplayer menu exposes explicit 3-second local record/playback and discard.
- No automatic capture, network transmission, persistence or audio in diagnostics.
- Cancellation on menu close, map/scene exit, leave, focus loss and menu error (tick-driven).
- No change to the relay, stable worktree, installed runtime, or auto-update.
## Verification
- dotnet build -c Release: PASS, zero warnings and errors.
- Local relay regression: 10/10 pass (multimap and discovery).
- git diff --check: PASS; main worktree clean.
- Another Jibbers instance (tweak-parity-test) was running; no launch or replacement performed.
- No actual microphone capture/playback, runtime logs, visual or two-client validation yet.
## Next gate
1. Stage a separate runtime/profile and launch only when the current game is closed.
2. Load a map, F8 > Multiplayer > VOICE TEST; speak, listen, verify stop/discard.
3. Inspect VOICE_PROBE_* log markers; verify cancellation and no microphone use at idle.
4. Validate Opus bindings and a separate authenticated encrypted voice transport.
5. Add peer spatial playback, opt-in push-to-talk, muting, and two-client tests.
6. No production deployment until explicitly approved and runtime tests pass.
