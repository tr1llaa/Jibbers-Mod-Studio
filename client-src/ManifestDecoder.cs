using System.Text.Json;
namespace MultiplayerProtocol;

// .NET 6 compatible reference decoder. One per connection. Process every
// ordered message before dropping/coalescing any downstream snapshots.
public sealed class ManifestDecoder {
    static readonly HashSet<string> Fields=new(StringComparer.Ordinal){"parts","look","equipment","equipment2","garments","rigid","cloth","sport"};
    Dictionary<string,Dictionary<string,string>> cache=new(StringComparer.Ordinal);
    public void Reset()=>cache.Clear();
    public string Decode(string message) {
        using var doc=JsonDocument.Parse(message);
        var root=doc.RootElement;
        if(root.GetProperty("type").GetString()!="snapshot"||root.GetProperty("players").ValueKind!=JsonValueKind.Array||root.GetProperty("players").GetArrayLength()>7)
            throw new InvalidDataException("Invalid membership");
        var next=new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
        using var stream=new MemoryStream();
        using(var w=new Utf8JsonWriter(stream)){
            w.WriteStartObject();w.WriteString("type","snapshot");w.WriteStartArray("players");
            foreach(var row in root.GetProperty("players").EnumerateArray()){
                string id=row.GetProperty("id").GetString()??"";
                if(id.Length!=12||id.Any(c=>!(c>='0'&&c<='9'||c>='a'&&c<='f'))||next.ContainsKey(id))throw new InvalidDataException("Invalid identity");
                var pose=row.GetProperty("pose");
                if(pose.ValueKind!=JsonValueKind.Object||pose.EnumerateObject().Any(kv=>Fields.Contains(kv.Name)))throw new InvalidDataException("Unexpected inline manifest");
                Dictionary<string,string> manifest;
                if(row.TryGetProperty("manifest",out var full)){
                    if(full.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Invalid manifest");
                    manifest=new(StringComparer.Ordinal);
                    foreach(var field in full.EnumerateObject()){
                        if(!Fields.Contains(field.Name)||field.Value.ValueKind!=JsonValueKind.String||!manifest.TryAdd(field.Name,field.Value.GetString()!))throw new InvalidDataException("Invalid manifest field");
                    }
                }else if(!cache.TryGetValue(id,out manifest!))throw new InvalidDataException("Missing initial manifest");
                next.Add(id,manifest);
                w.WriteStartObject();
                foreach(var field in row.EnumerateObject())if(field.Name!="manifest"&&field.Name!="pose")field.WriteTo(w);
                w.WriteStartObject("pose");
                foreach(var field in pose.EnumerateObject())field.WriteTo(w);
                foreach(var field in manifest)w.WriteString(field.Key,field.Value);
                w.WriteEndObject();w.WriteEndObject();
            }
            w.WriteEndArray();w.WriteEndObject();
        }
        var result=System.Text.Encoding.UTF8.GetString(stream.ToArray());
        cache=next;
        return result;
    }
}
