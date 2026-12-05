# v0.4.26 - Clothing fit fix

- Fixes native outfit rebuild resetting unchanged pants bagginess from 0.25 to 1.0, causing oversized clothing in gameplay and the preview.
- Preserves original fit using validated native CPU/GPU shape data; checks unchanged garment edge lengths, surface area and settled geometry before committing.
- Verified local T-shirt -> Softshell -> Carhartt -> original shirt cycle. Final production path verified a fresh jacket swap.
- Experimental live geometry remains opt-in. Multiplayer visual sync and forced rollback remain unverified. Gold chain, custom pants geometry and unsupported equipment are not enabled by this update.
- No relay changes.

Build and managed regression checks passed. This release includes the verified fix only.
