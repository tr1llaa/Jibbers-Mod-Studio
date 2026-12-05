import UnityPy,pathlib,json,base64,gzip,copy,numpy as np
root=pathlib.Path(r'E:\SteamLibrary\steamapps\common\Jibbers Demo\Jibbers_Data'); base=pathlib.Path.home()/'Downloads/JibbersMaps'; stage=base/'fractal-mesh-stage';stage.mkdir(exist_ok=True)
j=json.loads((base/'c4010c05-63e4-48b0-a790-02e0ac692bbf.jbrmap').read_text());e=UnityPy.load(str(root/'sharedassets1.assets'));a=next(o for o in e.objects if o.path_id==36);af=a.assets_file; ids={}; total=0
for i,(name,v) in enumerate(j['mesh-library'].items()):
 n=v['vertex-count'];q=copy.copy(a);q.path_id=100000+i;q.data=None; d=q.read();d.m_Name=name;ids[name]=q.path_id
 def arr(key,k):
  raw=v.get(key)
  if not raw:return np.zeros((n,k),dtype='<f4')
  x=np.frombuffer(gzip.decompress(base64.b64decode(raw)),dtype='<f4');assert x.size==n*k,(name,key,x.size,n*k);return x.reshape(n,k)
 pos=arr('vertices',3);nor=arr('normals',3);tan=arr('tangents',4);uv=arr('uvs',2);assert np.isfinite(pos).all();data=np.concatenate((pos,nor,tan,uv),axis=1).astype('<f4');d.m_VertexData.m_VertexCount=n;d.m_VertexData.m_DataSize=data.tobytes();d.m_IndexFormat=1;d.m_IsReadable=True
 indices=[]; subs=[];lods=[];first=0;lo=pos.min(axis=0);hi=pos.max(axis=0)
 def bounds(b,lo,hi):
  for k,x in enumerate('xyz'):setattr(b.m_Center,x,float((lo[k]+hi[k])/2));setattr(b.m_Extent,x,float((hi[k]-lo[k])/2))
 bounds(d.m_LocalAABB,lo,hi)
 for si in range(v['submesh-count']):
  ix=np.frombuffer(gzip.decompress(base64.b64decode(v[f'triangles-{si}'])),dtype='<u4');assert len(ix)%3==0 and (len(ix)==0 or int(ix.max())<n),(name,si);s=copy.deepcopy(d.m_SubMeshes[0]);s.firstByte=first*4;s.indexCount=len(ix);s.firstVertex=int(ix.min()) if len(ix) else 0;s.vertexCount=int(ix.max())-s.firstVertex+1 if len(ix) else 0;s.baseVertex=0;s.topology=0
  if len(ix):bounds(s.localAABB,pos[ix].min(axis=0),pos[ix].max(axis=0))
  subs.append(s);lods.append(copy.deepcopy(d.m_MeshLodInfo.m_SubMeshes[0]));indices.append(ix);first+=len(ix)
 d.m_SubMeshes=subs;d.m_MeshLodInfo.m_SubMeshes=lods;d.m_IndexBuffer=list(np.concatenate(indices).tobytes()) if indices else [];d.save();af.objects[q.path_id]=q;total+=n
 if i%25==0:print('Mesh',i+1,name,n,flush=True)
(stage/'sharedassets1.assets').write_bytes(af.save());(stage/'mesh-ids.json').write_text(json.dumps(ids,indent=2)); print('MESH LIBRARY SAVED',len(ids),total,(stage/'sharedassets1.assets').stat().st_size,flush=True)
check=UnityPy.load(str(stage/'sharedassets1.assets'));by={x.path_id:x for x in check.objects};assert all(i in by for i in ids.values());
for name,i in ids.items():
 d=by[i].read();v=j['mesh-library'][name];assert d.m_VertexData.m_VertexCount==v['vertex-count'];assert len(d.m_VertexData.m_DataSize)==v['vertex-count']*48;assert len(d.m_SubMeshes)==v['submesh-count'];assert d.m_IndexFormat==1
print('ROUNDTRIP PASS',len(ids),flush=True)
