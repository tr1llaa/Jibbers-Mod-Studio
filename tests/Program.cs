using MultiplayerProtocol;
int n=0;
void Check(bool x,string label){if(!x)throw new Exception(label);n++;Console.WriteLine("PASS "+label);}
var g=new VisualChangeGate();
Check(g.Ready("new",0,0),"first rider immediate");
g.Reset();
Check(!g.Ready("rig-a",0,2.5),"initial topology change deferred");
Check(!g.Ready("rig-a",2.49,2.5),"wait full settle interval");
Check(g.Ready("rig-a",2.5,2.5),"stable topology accepted");
g.Reset();
Check(!g.Ready("a",3,2.5)&&!g.Ready("b",4,2.5)&&!g.Ready("a",5,2.5),"oscillation restarts settle timer");
Check(!g.Ready(null,5.1,2.5)&&!g.Ready("a",8,2.5),"return to installed appearance clears pending");
g.Reset();
for(int i=0;i<1000;i++)if(g.Ready(i%2==0?"a":"b",i*.033,2.5))throw new Exception("transient rebuild");
Check(true,"1000 alternating pose descriptors cause no rebuild");
Check(g.Ready("b",36,2.5),"stable final appearance eventually applied");
g.Reset();
Check(g.Ready("cloth",40,0),"ready cloth not delayed by topology debounce");
var h=new VisualChangeGate();g.Reset();
Check(!g.Ready("a",41,2.5)&&!h.Ready("a",43,2.5)&&g.Ready("a",44,2.5)&&!h.Ready("a",44,2.5),"independent peer timers");
g.Reset();Check(!g.Ready("equipment",50,1)&&g.Ready("equipment",51,1),"equipment change settles");
string Encode(float scale,uint mesh=2){using var m=new MemoryStream();using var w=new BinaryWriter(m);w.Write(1u);w.Write(mesh);w.Write(scale);w.Write(1f);w.Write(1f);return Convert.ToBase64String(m.ToArray());}
Check(EquipmentIdentity.Equivalent(Encode(1),true,Encode(1.1f),true,false),"prior scale-only fix preserved");
Check(!EquipmentIdentity.Equivalent(Encode(1),true,Encode(1,3),true,false),"genuine equipment swap still rebuilds");

var disposed=new List<string>();
var cache=new SharedAssetCache<string>(100,3,disposed.Add);
cache.Add("texture-a","A",40);
Check(cache.Acquire("texture-a")=="A"&&cache.Count==1,"two avatars share the exact texture");
cache.Release("texture-a");cache.Trim(true);
Check(disposed.Count==0,"one avatar leaving cannot destroy a shared live texture");
cache.Release("texture-a");
Check(cache.Acquire("texture-a")=="A","unreferenced texture reused during rebuild");
cache.Release("texture-a");
cache.Add("mesh-b","B",40);cache.Release("mesh-b");
cache.Add("mesh-c","C",40);
Check(disposed.SequenceEqual(new[]{"A"}),"least recently used idle asset evicted");
cache.Add("mesh-d","D",80);
Check(disposed.SequenceEqual(new[]{"A","B"})&&cache.Cost==120,"active assets remain intact even over cache budget");
cache.Release("mesh-c");Check(disposed.Last()=="C"&&cache.Cost==80,"released asset evicted to reclaim budget");
cache.Release("mesh-d");cache.Trim(true);
Check(cache.Count==0&&cache.Cost==0&&disposed.Last()=="D","disconnect clears idle cache");
Check(cache.Acquire("different-capture")==null,"different exact cloth capture misses cache");
var cloth=new SharedAssetCache<string>(100,2,disposed.Add);
cloth.Add("same-snapshot|body-1|joints-a|top","mesh1",20);
Check(cloth.Acquire("same-snapshot|body-2|joints-a|top")==null&&cloth.Acquire("same-snapshot|body-1|joints-b|top")==null&&cloth.Acquire("same-snapshot|body-1|joints-a|pants")==null,"body, joint mapping and garment layer identities isolated");
Check(cloth.Acquire("same-snapshot|body-1|joints-a|top")=="mesh1","identical cloth identity shares mesh");
cloth.Release("same-snapshot|body-1|joints-a|top");cloth.Release("same-snapshot|body-1|joints-a|top");cloth.Trim(true);
try{cloth.Release("not-owned");throw new Exception("unbalanced release accepted");}catch(InvalidOperationException){}
Check(true,"unbalanced release detected");

var bind=new float[]{1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1};
SportMeshCodec.Vertex Vert(float x,float y)=>new(new[]{x,y,0f},new[]{0f,0f,1f},new[]{1f,0f,0f,1f},new[]{x,y},new byte[]{0,0,0,0},new[]{1f,0f,0f,0f});
SportMeshCodec.Piece Ski(uint node,byte slot)=>new(node,slot,new[]{1f,1f,1f},new[]{new SportMeshCodec.Bone(node,new[]{1f,1f,1f},bind)},new[]{Vert(0,0),Vert(1,0),Vert(0,1)},new[]{new[]{0,1,2}});
var skiBytes=SportMeshCodec.Encode(new[]{Ski(10,0),Ski(11,0)});
var two=SportMeshCodec.Decode(skiBytes);
Check(two.Length==2&&two[0].Slot==0&&two[1].Node==11,"two distinct ski pieces preserved");
Check(two[0].Vertices[1].Position.SequenceEqual(new[]{1f,0f,0f})&&two[0].Bones[0].Bind.SequenceEqual(bind)&&two[0].Triangles[0].SequenceEqual(new[]{0,1,2}),"geometry, weights and bind pose roundtrip");
Check(SportMeshCodec.Encode(two).SequenceEqual(skiBytes),"binary roundtrip exact");
var boardBytes=SportMeshCodec.Encode(new[]{Ski(12,1)});
Check(SportMeshCodec.Decode(boardBytes)[0].Slot==1,"board is distinct from skis");
void Reject(Action f,string label){bool rejected=false;try{f();}catch(Exception ex) when(ex is InvalidDataException||ex is EndOfStreamException){rejected=true;}Check(rejected,label);}
Reject(()=>SportMeshCodec.Decode(skiBytes[..^1]),"truncated asset rejected");
Reject(()=>SportMeshCodec.Decode(skiBytes.Concat(new byte[]{0}).ToArray()),"trailing asset data rejected");
Reject(()=>SportMeshCodec.Encode(new[]{Ski(10,0),Ski(10,0)}),"duplicate renderer identities rejected");
Reject(()=>SportMeshCodec.Encode(new[]{Ski(10,2)}),"invalid sport rejected");
var bad=Ski(10,0);bad.Vertices[0].Position[0]=float.NaN;
Reject(()=>SportMeshCodec.Encode(new[]{bad}),"nonfinite geometry rejected");
bad=Ski(10,0);bad.Vertices[0].Bones[0]=1;
Reject(()=>SportMeshCodec.Encode(new[]{bad}),"out of range bone rejected");
bad=Ski(10,0);bad.Vertices[0].Weights[0]=.5f;
Reject(()=>SportMeshCodec.Encode(new[]{bad}),"invalid weight sum rejected");
bad=Ski(10,0);bad.Triangles[0][2]=3;
Reject(()=>SportMeshCodec.Encode(new[]{bad}),"out of range triangle rejected");
Reject(()=>SportMeshCodec.Decode(new byte[SportMeshCodec.MaxBytes+1]),"oversize asset rejected");
var decoder=new ManifestDecoder();
string hash=new string('a',64);
string raw=System.Text.Json.JsonSerializer.Serialize(new{type="snapshot",players=new[]{new{id="abcdefabcdef",pose=new{position=new[]{0,0,0}},manifest=new{sport=hash}}}});
Check(decoder.Decode(raw).Contains(hash),"new sport manifest decoded");
string omitted=System.Text.Json.JsonSerializer.Serialize(new{type="snapshot",players=new[]{new{id="abcdefabcdef",pose=new{position=new[]{0,0,0}}}}});
Check(decoder.Decode(omitted).Contains(hash),"sport manifest persists when unchanged");
string cleared=System.Text.Json.JsonSerializer.Serialize(new{type="snapshot",players=new[]{new{id="abcdefabcdef",pose=new{position=new[]{0,0,0}},manifest=new Dictionary<string,string>()}}});
Check(!decoder.Decode(cleared).Contains(hash),"sport removal clears cached manifest");
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,"ski-test.bin"),skiBytes);
File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory,"board-test.bin"),boardBytes);
Console.WriteLine($"{n}/{n} checks passed");


