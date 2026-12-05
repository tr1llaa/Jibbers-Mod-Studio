using System.Text.Json;
using System.Security.Cryptography;
// Profile-local cosmetic choices, not an installer or game asset mutation.
internal sealed class SavedCosmetic {
 public int id{get;set;}
 public string slot{get;set;}="";
 public string name{get;set;}="";
 public string parent{get;set;}="";
 public string kind{get;set;}="";
 public string compatibility{get;set;}="";
 public string choice{get;set;}="";
 public string texture{get;set;}="";
 public string geometry{get;set;}="";
}
internal static class CosmeticSaveStore {
 internal const int Limit=128*1024;
 internal static string Hash(string path,long limit){
   if(string.IsNullOrEmpty(path))return "";
   var info=new FileInfo(path);
   if(!info.Exists||info.Length<=0||info.Length>limit||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Cosmetic asset unavailable");
   using var sha=SHA256.Create();using var file=File.OpenRead(path);
   return Convert.ToHexString(sha.ComputeHash(file)).ToLowerInvariant();
 }
 internal static bool Valid(SavedCosmetic e,string slot){
   bool Digest(string s)=>s!=null&&(s.Length==0||s.Length==64&&s.All(c=>c>='0'&&c<='9'||c>='a'&&c<='f'));
   return e!=null&&(e.slot==slot||e.slot=="accessory"&&e.compatibility=="rigid"&&Guid.TryParse(e.parent,out var parent)&&slot=="accessory:"+parent.ToString("D"))&&e.id>0&&e.name!=null&&e.name.Length<=512&&e.parent!=null&&e.parent.Length<=128&&e.kind is "skin" or "model"&&(e.compatibility is "live" or "cloth-skin" or "rigid"||e.compatibility=="cloth-model"&&e.kind=="skin"&&(e.slot is "top" or "pants"))&&e.choice!=null&&e.choice.Length<=128&&Digest(e.texture)&&Digest(e.geometry);
 }
 internal static Dictionary<string,SavedCosmetic> Read(string path){
   if(!File.Exists(path))return new(StringComparer.Ordinal);
   var info=new FileInfo(path);
   if(info.Length<1||info.Length>Limit||(info.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid cosmetic save");
   var result=JsonSerializer.Deserialize<Dictionary<string,SavedCosmetic>>(File.ReadAllBytes(path))??throw new InvalidDataException("Invalid cosmetic save");
   if(result.Count>24||result.Any(x=>!Valid(x.Value,x.Key)))throw new InvalidDataException("Invalid cosmetic save records");
   return result;
 }
 internal static void Write(string path,Dictionary<string,SavedCosmetic> records){
   if(records.Count>24||records.Any(x=>!Valid(x.Value,x.Key)))throw new InvalidDataException("Invalid cosmetic save records");
   var bytes=JsonSerializer.SerializeToUtf8Bytes(records,new JsonSerializerOptions{WriteIndented=true});if(bytes.Length>Limit)throw new InvalidDataException("Cosmetic save too large");
   Directory.CreateDirectory(Path.GetDirectoryName(path)!);
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(bytes);stream.Flush(true);}File.Move(temp,path,true);}
   finally{if(File.Exists(temp))File.Delete(temp);}
 }
}
