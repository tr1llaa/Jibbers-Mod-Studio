using System.Net;
using System.Net.Sockets;
using System.Text.Json;
namespace MultiplayerProtocol;

// Explicit owner-provided configuration for a restricted test network.
// Absence preserves the protected production relay; malformed config fails closed.
public sealed record RelayEndpoint(string Host,int Port,string Pin,bool NoCode) {
    public static RelayEndpoint Load(string path,string defaultHost,int defaultPort,string defaultPin){
        if(!File.Exists(path))return new(defaultHost,defaultPort,defaultPin,false);
        if(new FileInfo(path).Length>4096)throw new InvalidDataException("Oversized test endpoint");
        using var doc=JsonDocument.Parse(File.ReadAllText(path));
        var r=doc.RootElement;
        if(r.GetProperty("protocol").GetString()!="jibbers-private-game-test-v1"||r.GetProperty("no_code").ValueKind!=JsonValueKind.True)
            throw new InvalidDataException("Invalid private test endpoint");
        string host=r.GetProperty("host").GetString()??"",pin=r.GetProperty("pin").GetString()??"";
        int port=r.GetProperty("port").GetInt32();
        if(!IPAddress.TryParse(host,out var ip)||ip.AddressFamily!=AddressFamily.InterNetwork||ip.ToString()!=host||!Private(ip.GetAddressBytes())||port<1||port>65535||pin.Length!=64||!pin.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid private test endpoint");
        return new(host,port,pin.ToUpperInvariant(),true);
    }
    static bool Private(byte[] a)=>a[0]==127||a[0]==10||(a[0]==172&&a[1]>=16&&a[1]<=31)||(a[0]==192&&a[1]==168)||(a[0]==100&&a[1]>=64&&a[1]<=127);
}
