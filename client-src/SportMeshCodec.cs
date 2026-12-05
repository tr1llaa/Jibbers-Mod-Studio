namespace MultiplayerProtocol;
// Explicit bounded data format: never deserialize native Unity objects or code.
public static class SportMeshCodec {
    public const int MaxBytes=640*1024, MaxVertices=8000;
    public sealed record Bone(uint Id,float[] Scale,float[] Bind);
    public sealed record Vertex(float[] Position,float[] Normal,float[] Tangent,float[] Uv,byte[] Bones,float[] Weights);
    public sealed record Piece(uint Node,byte Slot,float[] Scale,Bone[] Bones,Vertex[] Vertices,int[][] Triangles);
    static void Require(bool ok){if(!ok)throw new InvalidDataException("Invalid sport mesh");}
    static bool Valid(float[] data,int n,float limit)=>data.Length==n&&data.All(x=>float.IsFinite(x)&&Math.Abs(x)<=limit);
    static bool Scale(float[] data)=>Valid(data,3,1000)&&data.All(x=>Math.Abs(x)>=.000001f);
    static void Floats(BinaryWriter w,float[] a){foreach(float x in a)w.Write(x);}
    static float[] Floats(BinaryReader r,int n){var a=new float[n];for(int i=0;i<n;i++)a[i]=r.ReadSingle();return a;}
    public static byte[] Encode(Piece[] pieces){
        using var s=new MemoryStream();using var w=new BinaryWriter(s);
        Require(pieces.Length is >=1 and <=2);
        w.Write(0x3147534Au);w.Write((byte)pieces.Length);
        foreach(var p in pieces){
            Require(p.Bones.Length is >=1 and <=64&&p.Vertices.Length is >=3 and <=MaxVertices&&p.Triangles.Length is >=1 and <=4);
            w.Write(p.Node);w.Write(p.Slot);Floats(w,p.Scale);w.Write((byte)p.Bones.Length);w.Write((ushort)p.Vertices.Length);w.Write((byte)p.Triangles.Length);
            foreach(var b in p.Bones){w.Write(b.Id);Floats(w,b.Scale);Floats(w,b.Bind);}
            foreach(var v in p.Vertices){Floats(w,v.Position);Floats(w,v.Normal);Floats(w,v.Tangent);Floats(w,v.Uv);w.Write(v.Bones);Floats(w,v.Weights);}
            foreach(var sub in p.Triangles){Require(sub.Length is >=3 and <=48000&&sub.Length%3==0);w.Write(sub.Length);foreach(int i in sub){Require(i>=0&&i<p.Vertices.Length);w.Write((ushort)i);}}
            Require(s.Length<=MaxBytes);
        }
        var bytes=s.ToArray();Decode(bytes);return bytes;
    }
    public static Piece[] Decode(byte[] bytes){
        Require(bytes.Length>=5&&bytes.Length<=MaxBytes);
        using var s=new MemoryStream(bytes,false);using var r=new BinaryReader(s);
        Require(r.ReadUInt32()==0x3147534Au);int count=r.ReadByte();Require(count is >=1 and <=2);
        var result=new Piece[count];var nodes=new HashSet<uint>();
        for(int k=0;k<count;k++){
            uint node=r.ReadUInt32();byte slot=r.ReadByte();var scale=Floats(r,3);int nb=r.ReadByte(),nv=r.ReadUInt16(),ns=r.ReadByte();
            Require(nodes.Add(node)&&slot<=1&&Scale(scale)&&nb is >=1 and <=64&&nv is >=3 and <=MaxVertices&&ns is >=1 and <=4);
            Require(s.Length-s.Position>=(long)nb*80+(long)nv*68+ns*10);
            var bones=new Bone[nb];
            for(int i=0;i<nb;i++){uint id=r.ReadUInt32();var bs=Floats(r,3);var bind=Floats(r,16);Require(Scale(bs)&&Valid(bind,16,1000000));bones[i]=new(id,bs,bind);}
            var vertices=new Vertex[nv];
            for(int i=0;i<nv;i++){
                var p=Floats(r,3);var n=Floats(r,3);var t=Floats(r,4);var uv=Floats(r,2);var bi=r.ReadBytes(4);var bw=Floats(r,4);
                Require(Valid(p,3,100)&&Valid(n,3,10)&&Valid(t,4,10)&&Valid(uv,2,100)&&bi.Length==4&&bi.All(x=>x<nb)&&Valid(bw,4,1)&&bw.All(x=>x>=0)&&Math.Abs(bw.Sum()-1)<=.02f);
                vertices[i]=new(p,n,t,uv,bi,bw);
            }
            var tris=new int[ns][];
            for(int j=0;j<ns;j++){int length=r.ReadInt32();Require(length is >=3 and <=48000&&length%3==0&&s.Length-s.Position>=length*2L);var indices=new int[length];for(int i=0;i<length;i++){int v=r.ReadUInt16();Require(v<nv);indices[i]=v;}tris[j]=indices;}
            result[k]=new(node,slot,scale,bones,vertices,tris);
        }
        Require(s.Position==s.Length);return result;
    }
}
