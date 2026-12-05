using System.Buffers.Binary;
namespace MultiplayerProtocol;
public static class EquipmentIdentity {
    readonly record struct Part(uint Mesh,float X,float Y,float Z);
    static bool Read(string? value,bool wide,out Dictionary<uint,Part> parts){
        parts=new();
        if(string.IsNullOrEmpty(value))return true;
        if(value.Length>(wide?1068:800))return false;
        byte[] data;
        try{data=Convert.FromBase64String(value);}catch(FormatException){return false;}
        int stride=wide?20:14;
        if(data.Length%stride!=0||data.Length>stride*40)return false;
        for(int offset=0;offset<data.Length;offset+=stride){
            var span=data.AsSpan(offset,stride);
            uint id=BinaryPrimitives.ReadUInt32LittleEndian(span),mesh=BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
            float x=Scale(span[8..],wide),y=Scale(span[(wide?12:10)..],wide),z=Scale(span[(wide?16:12)..],wide);
            if(mesh==0||!Valid(x,wide)||!Valid(y,wide)||!Valid(z,wide)||!parts.TryAdd(id,new(mesh,x,y,z)))return false;
        }
        return true;
    }
    static float Scale(ReadOnlySpan<byte> b,bool wide)=>wide?BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(b)):BinaryPrimitives.ReadInt16LittleEndian(b)/1000f;
    static bool Valid(float x,bool wide)=>float.IsFinite(x)&&Math.Abs(x)<=(wide?1000:20)&&Math.Abs(x)>=(wide?.000001f:.001f);
    // Compare against installed geometry, not the previous network sample.
    // Sign flips and real model/scale changes still trigger reconstruction.
    static bool Near(float a,float b)=>Math.Sign(a)==Math.Sign(b)&&Math.Abs(a-b)<=Math.Max(.000001f,Math.Max(Math.Abs(a),Math.Abs(b))*.005f);
    public static bool Equivalent(string? a,bool aWide,string? b,bool bWide,bool compareScale=true){
        if(aWide==bWide&&string.Equals(a??"",b??"",StringComparison.Ordinal))return true;
        if(!Read(a,aWide,out var x)||!Read(b,bWide,out var y)||x.Count!=y.Count)return false;
        foreach(var (id,p) in x)
            if(!y.TryGetValue(id,out var q)||p.Mesh!=q.Mesh||(compareScale&&(!Near(p.X,q.X)||!Near(p.Y,q.Y)||!Near(p.Z,q.Z))))return false;
        return true;
    }
}
