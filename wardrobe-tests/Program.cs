var root=Path.Combine(Path.GetTempPath(),"cosmetic-tests-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int passed=0;
void Check(bool pass,string label){if(!pass)throw new Exception(label);passed++;Console.WriteLine("PASS "+label);}
try{
 var path=Path.Combine(root,"saved-cosmetics.json");
 var skin=Path.Combine(root,"skin.png");File.WriteAllBytes(skin,new byte[]{1,2,3});
 var rec=new SavedCosmetic{id=123,slot="pants",name="Variant A",kind="skin",compatibility="live",texture=CosmeticSaveStore.Hash(skin,100)};
 Check(CosmeticSaveStore.Read(path).Count==0,"missing save");
 CosmeticSaveStore.Write(path,new(){["pants"]=rec});
 var loaded=CosmeticSaveStore.Read(path);
 Check(loaded.Count==1&&loaded["pants"].texture==rec.texture&&loaded["pants"].name=="Variant A","roundtrip");
 File.WriteAllBytes(skin,new byte[]{1,2,4});Check(CosmeticSaveStore.Hash(skin,100)!=rec.texture,"changed skin detected");
 var helmet=new SavedCosmetic{id=456,slot="helmet",name="Model",kind="model",compatibility="rigid",geometry=new string('a',64)};
 loaded["helmet"]=helmet;CosmeticSaveStore.Write(path,loaded);
 Check(CosmeticSaveStore.Read(path).Count==2,"preserve other slots");
 loaded.Remove("pants");CosmeticSaveStore.Write(path,loaded);
 Check(CosmeticSaveStore.Read(path).Count==1&&CosmeticSaveStore.Read(path).ContainsKey("helmet"),"single slot reset");
 byte[] before=File.ReadAllBytes(path);
 try{CosmeticSaveStore.Write(path,new(){["goggles"]=helmet});throw new Exception("invalid accepted");}catch(InvalidDataException){}
 Check(File.ReadAllBytes(path).SequenceEqual(before),"invalid write preserves previous save");
 CosmeticSaveStore.Write(path,new());
 Check(CosmeticSaveStore.Read(path).Count==0,"reset all");
 File.WriteAllText(path,"{broken");try{CosmeticSaveStore.Read(path);throw new Exception("corrupt accepted");}catch(System.Text.Json.JsonException){}
 Check(File.ReadAllText(path)=="{broken","corrupt save not overwritten");
 Check(!Directory.EnumerateFiles(root,"*.tmp").Any(),"temporary cleanup");
 var top=new SavedCosmetic{id=6539126,slot="top",name="Oakley Bark Logo Hoodie",parent="aaebf323-598f-4f68-927a-3e69c6040107",kind="skin",compatibility="cloth-model",choice=new string('a',64),texture=new string('b',64),geometry=new string('c',64)};
 CosmeticSaveStore.Write(path,new(){["top"]=top});
 Check(CosmeticSaveStore.Read(path)["top"].choice==top.choice,"cloth-model labelled jacket skin roundtrip");
 top.kind="model";Check(!CosmeticSaveStore.Valid(top,"top"),"geometry-only model rejected");
 top.kind="skin";top.slot="pants";Check(CosmeticSaveStore.Valid(top,"pants"),"native pants skin save accepted");top.slot="boots";Check(!CosmeticSaveStore.Valid(top,"boots"),"unsupported cloth-model slot rejected");
 var a=new SavedCosmetic{id=1,slot="accessory",name="Pack",parent="12345678-1234-1234-1234-123456789abc",kind="model",compatibility="rigid"};
 var b=new SavedCosmetic{id=2,slot="accessory",name="Prop",parent="12345678-1234-1234-1234-123456789abd",kind="model",compatibility="rigid"};
 CosmeticSaveStore.Write(path,new(){["accessory:"+a.parent]=a,["accessory:"+b.parent]=b});Check(CosmeticSaveStore.Read(path).Count==2,"multiple accessory persistence");
 Check(!CosmeticSaveStore.Valid(a,"accessory:"+b.parent),"accessory identity mismatch rejected");
 Check(CosmeticSaveStore.Valid(a,"accessory"),"legacy accessory save accepted");
 var points=Enumerable.Range(0,36).Select(i=>new System.Numerics.Vector3(i%6*.02f,i/6*.02f,0)).ToArray();
 var triangles=new List<int>();for(int y=0;y<5;y++)for(int x=0;x<5;x++){int i=y*6+x;triangles.AddRange(new[]{i,i+1,i+6,i+1,i+7,i+6});}
 var rotated=points.Select(v=>System.Numerics.Vector3.Transform(v,System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY,1.5f))+new System.Numerics.Vector3(1,2,3)).ToArray();
 Check(GarmentShapeMetrics.Measure(points,rotated,triangles.ToArray()).Acceptable,"shape invariant to pose");
 Check(!GarmentShapeMetrics.Measure(points,points.Select(v=>v*1.3f).ToArray(),triangles.ToArray()).Acceptable,"inflated cloth rejected");
 Check(!GarmentShapeMetrics.Measure(points,points.Select(v=>v*.5f).ToArray(),triangles.ToArray()).Acceptable,"collapsed cloth rejected");
 Check(GarmentShapeMetrics.Measure(points,points.Select(v=>v*1.03f).ToArray(),triangles.ToArray()).Acceptable,"minor elastic stretch accepted");
 Console.WriteLine($"COSMETIC AND SHAPE {passed}/{passed} checks passed");
}finally{Directory.Delete(root,true);}
