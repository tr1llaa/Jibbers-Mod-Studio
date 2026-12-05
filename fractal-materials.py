import UnityPy,pathlib,json,base64,gzip,copy,io,math
from PIL import Image
from UnityPy.classes import PPtr
base=pathlib.Path.home()/'Downloads/JibbersMaps';stage=base/'fractal-mesh-stage';j=json.loads((base/'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap').read_text());e=UnityPy.load(str(base/'fractal-test/sharedassets3.assets'));objs={o.path_id:o for o in e.objects};af=objs[8].assets_file;texids={};matids={}
def clone(o,id):
 q=copy.copy(o);q.path_id=id;q.data=None;return q,q.read()
for i,(name,v) in enumerate(j['texture-library'].items()):
 q,t=clone(objs[8],1000+i);raw=base64.b64decode(v['data']);raw=gzip.decompress(raw) if raw[:2]==b'\x1f\x8b' else raw;t.m_Name=name;t.m_ColorSpace=0 if v['linear'] else 1;t.m_TextureSettings.m_WrapU=t.m_TextureSettings.m_WrapV=t.m_TextureSettings.m_WrapW=0;t.m_TextureSettings.m_FilterMode=2
 if v['encoding']=='raw':
  t.m_Width=v['width'];t.m_Height=v['height'];t.m_TextureFormat=v['format'];t.image_data=raw;t.m_CompleteImageSize=len(raw);t.m_MipCount=int(math.log2(max(t.m_Width,t.m_Height)))+1 if v['mipmaps'] else 1;t.m_StreamData.path='';t.m_StreamData.offset=t.m_StreamData.size=0
 else:
  img=Image.open(io.BytesIO(raw)).convert('RGBA');assert img.size==(v['width'],v['height']);fmt=12 if img.getextrema()[-1][0]<255 else 10;t.set_image(img,target_format=fmt,mipmap_count=int(math.log2(max(img.size)))+1 if v['mipmaps'] else 1)
 t.save();af.objects[q.path_id]=q;texids[name]=q.path_id
 if i%20==0:print('Texture',i+1,name,flush=True)
parts=[p for c in j['chunks'].values() for o in list(c['custom-objects'].values())+list(c.get('tree-prototypes',{}).values()) for p in o['parts'].values()];mats={json.dumps(m,sort_keys=True):m for p in parts for m in p['materials'].values()}
for i,(key,v) in enumerate(mats.items()):
 q,m=clone(objs[3 if v['lit'] else 4],2000+i);m.m_Name=f'Fractal material {i}';prop=m.m_SavedProperties;fl=dict(prop.m_Floats);colors=dict(prop.m_Colors);tex=dict(prop.m_TexEnvs);mode=v['render-mode'];fl.update({'_RenderMode':mode,'_AlphaClip':1 if (mode==1 or '_ALPHATEST_ON' in v['keywords'].values()) else 0,'_Cutoff':v['alpha-cutoff'],'_Cull':v['cull-mode'],'_Metallic':v['metallic'],'_Smoothness':v['smoothness']});
 for key2,prefix in (('_BaseColor','base-color'),('_Color','base-color'),('_EmissionColor','emission-color')):
  if key2 in colors:
   c=colors[key2]
   for ch in 'rgba':setattr(c,ch,v.get(prefix+'-'+ch,1))
 for k,src in (('_BaseMap','base-tex'),('_MetallicMap','metallic-tex'),('_RoughnessMap','roughness-tex'),('_NormalMap','normal-tex'),('_EmissionMap','emission-tex')):
  if k in tex:
   z=tex[k];z.m_Texture.m_FileID=0;z.m_Texture.m_PathID=texids.get(v[src],0);z.m_Scale.x=v['tiling-x'];z.m_Scale.y=v['tiling-y'];z.m_Offset.x=v['offset-x'];z.m_Offset.y=v['offset-y']
 for k,p in v['extra-props'].items():
  if p['type']==0:fl[k]=p['v']
  elif p['type']==3 and k in tex:
   ref=p['ref'];z=tex[k]
   z.m_Texture.m_FileID=3 if ref=='snow-resources.assets-100' else 0
   z.m_Texture.m_PathID=372 if ref=='snow-resources.assets-100' else texids.get(ref,0)
  elif p['type'] in (1,2):
   c=copy.deepcopy(colors['_BaseColor']);c.r=p['x'];c.g=p['y'];c.b=p['z'];c.a=p['w'];colors[k]=c
 prop.m_Floats=list(fl.items());prop.m_Colors=list(colors.items());prop.m_TexEnvs=list(tex.items());kw=set(v['keywords'].values());
 if fl['_AlphaClip']:kw.add('_ALPHATEST_ON');m.m_CustomRenderQueue=2450
 elif mode==2:
  fl.update({'_Surface':1.0,'_SrcBlend':5.0,'_DstBlend':10.0,'_ZWrite':0.0});kw.add('_SURFACE_TYPE_TRANSPARENT');m.m_CustomRenderQueue=3000;prop.m_Floats=list(fl.items())
 # Match the real stock shader's local keyword set, not generic URP flags.
 allowed={'_ALPHATEST_ON'}
 if v['lit']:
  allowed.update(('_WIND_SWAY','_MOVING_PARTS','_RECEIVE_SHADOWS_OFF','_OVERLAY','_OVERLAY_FADE','_LIQUID'))
  for prop_name,keyword in (('_UseWindSway','_WIND_SWAY'),('_UseMovingParts','_MOVING_PARTS'),('_UseOverlay','_OVERLAY'),('_UseOverlayFade','_OVERLAY_FADE'),('_UseLiquid','_LIQUID')):
   if fl.get(prop_name,0)>.5:kw.add(keyword)
   else:kw.discard(keyword)
  if fl.get('_ReceiveShadows',1)<.5:kw.add('_RECEIVE_SHADOWS_OFF')
  else:kw.discard('_RECEIVE_SHADOWS_OFF')
 if not fl['_AlphaClip']:kw.discard('_ALPHATEST_ON')
 m.m_InvalidKeywords=[];m.m_ValidKeywords=sorted(kw & allowed);m.m_EnableInstancingVariants=True;m.save();af.objects[q.path_id]=q;matids[key]=q.path_id
(stage/'sharedassets3.assets').write_bytes(af.save());(stage/'material-ids.json').write_text(json.dumps(matids));(stage/'texture-ids.json').write_text(json.dumps(texids));print('MATERIALS SAVED',len(matids),'TEXTURES',len(texids),'bytes',(stage/'sharedassets3.assets').stat().st_size,flush=True)
