# Jibbers Mod Studio 0.4.25 — Live Wardrobe

- Live 3D character preview integrated with the main Hybrid Appearance menu; actual simulated local cloth geometry, sharper rendering and rotation controls.
- Expanded rigid model import, parent dependencies, multiple accessories and per-model XYZ move/rotate/uniform-scale controls with saved fit.
- Experimental live upper-clothing geometry changes: opt in under F8 > Settings > Experimental live clothing models. Original garment reset is available in Appearance. Live local jacket changes verified.
- Existing multiplayer cloth and rigid appearance channels retained. Live jacket sync needs a real two-client test; multiple accessories, poles and bindings are currently local-only and must be removed before joining. No relay protocol change.
- Gold-chain simulation disabled due to garment distortion; native pants/boots/gloves/equipment geometry is incomplete. Shovel orientation may require manual adjustment.
- Includes profile-recovery fixes from main and retains previous release features.
- No experimental map replacement included; map work paused.

Validation: zero build warnings/errors; 15 wardrobe managed checks, 51 release managed checks, 18 wardrobe Python tests, 43 relay tests, 22 release Python tests and 28 diagnostic checks passed. Combined game launched, wardrobe visuals and local native jacket geometry changes verified. Actual two-player visual sync not yet verified. Experimental mode off by default.
