"""Import every terrain chunk's primary and optional secondary snow masks; bind and verify materials."""
import UnityPy, pathlib, json, base64, gzip, io, copy, os
import numpy as np
from PIL import Image
from UnityPy.classes import PPtr

MAT_TEMPLATE = int(os.environ.get('SNOW_MAT', '6'))
A_MIX = float(os.environ.get('A_MIX', '0.0'))    # 0 = map's own A, 1 = full 255 A
VFLIP = int(os.environ.get('VFLIP', '1'))        # Unity raw texture rows are bottom-up; flip the PNG
SNOW_OUT = os.environ.get('SNOW_OUT', 'sharedassets3.assets')
print('material template', MAT_TEMPLATE, 'A_MIX', A_MIX, 'VFLIP', VFLIP, 'out', SNOW_OUT, flush=True)

base = pathlib.Path(r'C:\Users\Example\Downloads\JibbersMaps')
stage = base / 'fractal-mesh-stage'
out = base / 'fractal-full'; out.mkdir(exist_ok=True)
j = json.loads((base / 'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap').read_text())

# --------------------------------------------------------------- sharedassets3
env = UnityPy.load(str(stage / 'sharedassets3.assets'))
af = env.file
o = {x.path_id: x for x in env.objects}
assert 9 in o and 6 in o, 'snow mask / NewSnowTerrain templates missing'
tmpl_tex = o[9]
tmpl_mat = o[MAT_TEMPLATE]
d9 = tmpl_tex.read()
print('texture template:', d9.m_Name, 'fmt', d9.m_TextureFormat, d9.m_Width, d9.m_Height,
      'mip', d9.m_MipCount, 'cs', d9.m_ColorSpace, 'cis', d9.m_CompleteImageSize, flush=True)
d6 = tmpl_mat.read()
print('material template:', d6.m_Name, flush=True)

def clone(o, pid):
    q = copy.copy(o); q.path_id = pid; q.data = None; af.objects[pid] = q
    return q, q.read()

chunks = [j['chunks'][f'value-{i}'] for i in range(j['chunks-count'])]
terrain_ids = json.loads((base / 'fractal-test/terrain-ids.json').read_text())
assert len(chunks) == len(terrain_ids) and len(set(terrain_ids)) == len(chunks)
next_free = max(af.objects) + 1
def alloc(preferred):
    global next_free
    if preferred not in af.objects:
        return preferred
    while next_free in af.objects:
        next_free += 1
    return next_free

def write_mask(sm, preferred, name, alpha_mix=0):
    if sm['format'] != 4 or sm.get('mipmaps'):
        raise ValueError(f'{name}: only RGBA32 non-mipmapped snow masks are verified')
    raw = base64.b64decode(sm['data'], validate=True)
    if raw[:2] == b'\x1f\x8b':
        raw = gzip.decompress(raw)
    with Image.open(io.BytesIO(raw)) as source:
        if source.size != (sm['width'], sm['height']):
            raise ValueError(f'{name}: mask dimensions mismatch')
        img = source.convert('RGBA')
    if alpha_mix:
        arr = np.asarray(img).copy()
        a = arr[:, :, 3].astype(np.float32)
        arr[:, :, 3] = np.clip(a + (255.0-a)*alpha_mix, 0, 255).astype(np.uint8)
        img = Image.fromarray(arr)
    if VFLIP:
        img = img.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    rgba = img.tobytes()
    texid = alloc(preferred)
    q, d = clone(tmpl_tex, texid)
    d.m_Name = name
    d.m_Width, d.m_Height = sm['width'], sm['height']
    d.m_TextureFormat = 4
    d.m_ColorSpace = 0 if sm['linear'] else 1
    d.m_MipCount = 1
    d.m_TextureSettings.m_WrapU = d.m_TextureSettings.m_WrapV = d.m_TextureSettings.m_WrapW = 0
    d.m_TextureSettings.m_FilterMode = 2
    d.image_data = rgba
    d.m_CompleteImageSize = len(rgba)
    d.m_StreamData.path = ''
    d.m_StreamData.offset = d.m_StreamData.size = 0
    d.save()
    return texid

bindings = []
for i, c in enumerate(chunks):
    texid = write_mask(c['snow-mask'], 4000+i, f"{j['name']} SnowMask {i}", A_MIX)
    second = c.get('snow-mask-2')
    tex2 = write_mask(second, 6000+i, f"{j['name']} SnowMask2 {i}") if second else None
    matid = alloc(5000+i)
    qm, m = clone(tmpl_mat, matid)
    m.m_Name = f"{j['name']} Terrain {i}"
    prop = m.m_SavedProperties
    te = dict(prop.m_TexEnvs)
    for key, tid in (('_SnowMask',texid),('_SnowMask2',tex2)):
        if tid is None:
            continue
        z = te[key]; z.m_Texture.m_FileID = 0; z.m_Texture.m_PathID = tid
        z.m_Scale.x = z.m_Scale.y = 1.0; z.m_Offset.x = z.m_Offset.y = 0.0
    fl = dict(prop.m_Floats)
    fl['_SnowMask4Channel'] = 1.0 if c.get('snow-mask-4channel') else 0.0
    prop.m_TexEnvs = list(te.items()); prop.m_Floats = list(fl.items())
    m.save()
    bindings.append((terrain_ids[i],matid,texid,tex2))
    print(f'chunk {i}: tex {texid}, secondary {tex2} -> material {matid}', flush=True)

(out / SNOW_OUT).write_bytes(af.save())
print('sharedassets3 written', (out / SNOW_OUT).stat().st_size, flush=True)

# --------------------------------------------------------------- level3: Terrain material refs
envL = UnityPy.load(str(base / 'fractal-full/level3'))
afL = envL.file
oL = {x.path_id: x for x in envL.objects}
for tid, matid, texid, tex2 in bindings:
    t = oL[tid].read()
    t.m_MaterialTemplate = PPtr(m_FileID=4, m_PathID=matid, assetsfile=afL)
    t.save()
    print(f'Terrain {tid}: material -> (4,{matid})', flush=True)
(out / 'level3').write_bytes(afL.save())
print('level3 written', (out / 'level3').stat().st_size, flush=True)

# Fresh-load verification: every material and every terrain binding.
v = UnityPy.load(str(out / SNOW_OUT))
vo = {x.path_id: x for x in v.objects}
vl = UnityPy.load(str(out / 'level3'))
vlo = {x.path_id: x for x in vl.objects}
for i,(tid, matid, texid, tex2) in enumerate(bindings):
    md = vo[matid].read()
    te = dict(md.m_SavedProperties.m_TexEnvs)
    for key, pid, spec in (('_SnowMask',texid,chunks[i]['snow-mask']),
                           ('_SnowMask2',tex2,chunks[i].get('snow-mask-2'))):
        if pid is None:
            continue
        d = vo[pid].read()
        assert (d.m_Width,d.m_Height,d.m_TextureFormat)==(spec['width'],spec['height'],4)
        assert d.m_CompleteImageSize==spec['width']*spec['height']*4
        assert (te[key].m_Texture.m_FileID,te[key].m_Texture.m_PathID)==(0,pid)
    t = vlo[tid].read()
    assert (t.m_MaterialTemplate.m_FileID,t.m_MaterialTemplate.m_PathID)==(4,matid)
    print(f'verified chunk {i}: terrain {tid} material {matid} masks {texid}/{tex2}', flush=True)
