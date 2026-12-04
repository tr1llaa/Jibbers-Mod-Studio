using UnityEngine;
public sealed partial class MenuPlugin {
 // Compact bounded binary payload for a future separate appearance transfer.
 // Int16 millimetres and fixed-point UVs, no native object pointers.
 const int MpClothMaxBytes=640*1024;
 static byte[] MpEncodeStitch(MpClothSnapshot s){
   using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
   w.Write(0x3243474A);w.Write((byte)s.bones.Count);w.Write((byte)s.pieces.Count);
   short Q(float x,float mul)=>checked((short)Mathf.RoundToInt(x*mul));
   foreach(var pair in s.bones.OrderBy(x=>x.Key)){
     var b=pair.Value;w.Write(pair.Key);
     foreach(var v in new[]{b.p.x,b.p.y,b.p.z})w.Write(Q(v,1000));
     foreach(var v in new[]{b.q.x,b.q.y,b.q.z,b.q.w})w.Write(Q(v,32767));
     foreach(var v in new[]{b.scale.x,b.scale.y,b.scale.z})w.Write(Q(v,1000));
   }
   foreach(var p in s.pieces){
     w.Write((byte)p.layer);w.Write(p.vertices.Length);w.Write(p.indices.Length);
     byte C(float x)=>(byte)Mathf.RoundToInt((float.IsFinite(x)?Math.Clamp(x,0,1):0)*255);
     foreach(var c in new[]{p.tint.r,p.tint.g,p.tint.b,p.tint.a,p.smoothness,p.metallic})w.Write(C(c));
     for(int i=0;i<p.vertices.Length;i++){
       var v=p.vertices[i];var uv=p.uv[i];
       w.Write(Q(v.x,1000));w.Write(Q(v.y,1000));w.Write(Q(v.z,1000));w.Write(Q(uv.x,4000));w.Write(Q(uv.y,4000));
     }
     foreach(var index in p.indices)w.Write(checked((ushort)index));
   }
   if(stream.Length>MpClothMaxBytes)throw new InvalidDataException("Cloth snapshot exceeds budget");
   return stream.ToArray();
 }
 static MpClothSnapshot MpDecodeStitch(byte[] data){
   if(data.Length<6||data.Length>MpClothMaxBytes)throw new InvalidDataException("Cloth snapshot size");
   using var r=new BinaryReader(new MemoryStream(data,false));int version=r.ReadInt32();if(version!=0x3143474A&&version!=0x3243474A)throw new InvalidDataException("Cloth snapshot version");
   int boneCount=r.ReadByte(),pieceCount=r.ReadByte();
   if(boneCount<5||boneCount>64||pieceCount<1||pieceCount>2)throw new InvalidDataException("Cloth snapshot counts");
   var s=new MpClothSnapshot();
   Vector3 V(float div)=>new(r.ReadInt16()/div,r.ReadInt16()/div,r.ReadInt16()/div);
   for(int i=0;i<boneCount;i++){
     uint id=r.ReadUInt32();var p=V(1000);var q=new Quaternion(r.ReadInt16()/32767f,r.ReadInt16()/32767f,r.ReadInt16()/32767f,r.ReadInt16()/32767f);var scale=V(1000);
     if(!MpFinite(p,3)||!MpFinite(scale,20)||Math.Abs(scale.x)<.001f||Math.Abs(scale.y)<.001f||Math.Abs(scale.z)<.001f||Math.Abs(q.x*q.x+q.y*q.y+q.z*q.z+q.w*q.w-1)>.02f||!s.bones.TryAdd(id,(p,q.normalized,scale)))throw new InvalidDataException("Invalid cloth joint");
   }
   int total=0;var layers=new HashSet<int>();
   for(int j=0;j<pieceCount;j++){
     int layer=r.ReadByte(),n=r.ReadInt32(),count=r.ReadInt32();total+=n;
     if(layer>1||!layers.Add(layer)||n<10||n>12000||total>24000||count<3||count>72000||count%3!=0||(long)n*10+(long)count*2+(version==0x3243474A?6:0)>r.BaseStream.Length-r.BaseStream.Position)throw new InvalidDataException("Invalid cloth piece");
     var p=new MpClothPiece{layer=layer,vertices=new Vector3[n],uv=new Vector2[n],indices=new int[count]};
     if(version==0x3243474A){p.tint=new Color(r.ReadByte()/255f,r.ReadByte()/255f,r.ReadByte()/255f,r.ReadByte()/255f);p.smoothness=r.ReadByte()/255f;p.metallic=r.ReadByte()/255f;}
     else p.tint=layer==1?new Color(.6f,.65f,.7f):new Color(.2f,.22f,.25f);
     for(int i=0;i<n;i++){
       p.vertices[i]=V(1000);p.uv[i]=new(r.ReadInt16()/4000f,r.ReadInt16()/4000f);
       if(!MpFinite(p.vertices[i],3)||Math.Abs(p.uv[i].x)>8||Math.Abs(p.uv[i].y)>8)throw new InvalidDataException("Invalid cloth vertex");
     }
     for(int i=0;i<count;i++){int index=r.ReadUInt16();if(index>=n)throw new InvalidDataException("Invalid cloth index");p.indices[i]=index;}
     s.pieces.Add(p);
   }
   if(r.BaseStream.Position!=r.BaseStream.Length)throw new InvalidDataException("Trailing cloth data");
   return s;
 }
}
