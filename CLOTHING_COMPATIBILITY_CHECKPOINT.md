# Clothing compatibility checkpoint

Branch: fix/clothing-compatibility, base v0.4.24 (6b4ec6e). No push or release.

Implemented:
- Exact native head/chest/left-hand/right-hand anchors for accessories; head-only helmet and goggles remain constrained. Remote resolves same authored anchor via tracked native rider joint.
- Lossless exact OBJ corner welding fallback, bounded 32 MiB source/cache, 500k source coordinates per stream, 220k rendered vertices/180k triangles per model, 280k vertices/240k triangles per rider. Existing small geometry serialization remains unchanged.
- Persistence, local renderer and peer resolver share cache/geometry limits. No relay protocol change.
- Explicit dependency resolution for mixed packs, up to 32 published candidates/64 MiB; missing parent UUID and precise geometry rejection reasons surfaced. Relocated library included in parent resolution. Stock T-shirt color-only variants and PNG verification supported.

Validation: Release build 0 warnings/errors; 25 unit tests and 28 diagnostic checks passed (7 new clothing tests). Actual cached/downloaded mod preparation passed: Backpack 6447628 (213369 vertices, 155806 triangles, 18699786 JSON bytes), Stylish Backpack 6479492, 3 Hole Balaclava 6557838, black plaid hood 6458520, beer 6566400, Beanie + Headphones 6528450, Jacquard Beanie Angel 6531704. Exact peer geometry digests matched for both backpacks and hand accessory. Actual mod.io dependency lookup/download from skin 6557526 to model 6531704 restored the skin to rigid catalogue status in a separate test cache.

Not validated: actual in-game model render/fit, frame-time with multiple high-detail models, save/reload, multiplayer rendering/attachment alignment and mixed-version compatibility. Current Jibbers process belongs to another live-wardrobe development tree; left running and untouched. Pisski Boots v1 6565865 and Real Hands 6525053 still unsupported: require verified native paired equipment/slot replacement and cloth collider semantics. Custom pants, long sleeves, blocked slots, full character and other equipment geometry remain next-stage work. Do not bypass collision, rig, or UV validation.

Test app staged at test-app/Start Clothing Compatibility Test.cmd (separate audit library and private profile). Close any existing Jibbers instance first. First launch may initialize a new private game copy; no auto-updater. Test backpack, headwear and hand-held accessory; test multiplayer only with matching test builds.
