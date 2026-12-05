# Multiplayer Object Editor — v0.4.24

- Place objects while holding right mouse to look around.
- Click the six object catalogue buttons instead of using number keys. The selected object is highlighted. Release right mouse before clicking a catalogue item.
- Shared room objects replicate through the relay, including late joins and owner-only undo. Objects disappear when their owner disconnects.
- 12 objects per room; placement rate limited. All riders must use updated clients for shared editing. Existing clients remain compatible in rooms without shared objects.
- Retains required mod.io setup, Potato Mode, map compatibility, movesets and existing multiplayer features.

Validation: user accepted earlier multiplayer test build; combined build 0 warnings/errors; 51 managed checks, 43 relay tests, 18 Python tests and 28 diagnostics checks passed. Live production TLS two-peer rail placement/undo passed in isolated synthetic room. Signed update activation and application self-test passed. New clickable catalogue and simultaneous mouse input compiled but not yet manually retested in a game; two real clients' rendering/collisions and physics rebuild hitching remain unverified. Relay backup: jibbers-relay-049-pre-objects-024-20261205T085405Z. No local test keys or game assets published.

Close the game and reopen the launcher to receive the signed update. Windows installer is unsigned (same as prior releases).
