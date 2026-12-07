using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;
using Forge.Media;

string root=Path.Combine(Path.GetTempPath(),"ForgeMediaTests_"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
int count=0;
void Assert(bool b,string what){if(!b)throw new Exception(what);count++;Console.WriteLine("PASS "+what);}
string Hash(string path){using var s=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(s));}
void Write(string f,string s)=>File.WriteAllText(f,s,new System.Text.UTF8Encoding(false));
void Entry(ZipArchive z,string name,string content){using var s=new StreamWriter(z.CreateEntry(name).Open());s.Write(content);}
string Read(ZipArchive z,string n){using var r=new StreamReader(z.GetEntry(n)!.Open());return r.ReadToEnd();}
string mod=Path.Combine(root,"laredo.svrmod"),dir=Path.Combine(root,"laredo"),share=Path.Combine(root,"share.zip");
Directory.CreateDirectory(dir);
string original="type=superstar\r\nid=laredo\r\nbase=265\r\nattire2=attire2.pac\r\nattire2_name=Azul\r\nrender=render.dds\r\nmusic=9\r\ntitantron=23\r\nvoice=old.wav\r\nunknown=keep\r\n# notes\r\n";
Write(Path.Combine(dir,"manifest.txt"),original);Write(Path.Combine(dir,"ch.pac"),"body");
using(var z=ZipFile.Open(mod,ZipArchiveMode.Create))
{
    Entry(z,"manifest.txt",original);Entry(z,"ch.pac","body");Entry(z,"attire2.pac","attire");Entry(z,"render.dds","render");Entry(z,"old.wav","voice");Entry(z,"custom/sub.bin","keep");
}
using(var z=ZipFile.Open(share,ZipArchiveMode.Create)){z.CreateEntryFromFile(mod,"laredo.svrmod");Entry(z,"HD/a.dds","hd");}
string song=Path.Combine(root,"theme.mp3"),moves=Path.Combine(root,"moves.txt");
Write(song,"ID3 synthetic");Write(moves,"0x000=12\n0x1BE=555\n");
var c=new Choice("laredo",song,"","",moves,"333","","","LAREDOKID","12");
var req=new JsonObject{["command"]="port_project",["mod_id"]="laredo"};
var result=new JsonObject{["ok"]=true,["svrmod"]=mod,["out"]=dir,["share_zip"]=share};
try
{
    Assert(ExportMedia.IsTarget(req,c),"scope exact ID");
    Assert(!ExportMedia.IsTarget(new JsonObject{["command"]="port",["mod_id"]="other"},c),"other character unaffected");
    Assert(!ExportMedia.IsTarget(new JsonObject{["command"]="source_preview",["mod_id"]="laredo"},c),"preview unaffected");
    ExportMedia.Apply(req,result,c);
    string m;
    using(var z=ZipFile.OpenRead(mod))
    {
        m=Read(z,"manifest.txt");
        Assert(m.Contains("song=forge_song_")&&!m.Contains("music=9"),"theme replaces native ID");
        Assert(m.Contains("moves=forge_moves_")&&m.Contains("entrance=333")&&m.Contains("announcer=LAREDOKID")&&!m.Contains("voice=old.wav"),"moves entrance announcer");
        Assert(m.Contains("titantron=23")&&m.Contains("unknown=keep")&&m.Contains("attire2_name=Azul"),"unselected values preserved");
        Assert(Read(z,"ch.pac")=="body"&&Read(z,"attire2.pac")=="attire"&&Read(z,"render.dds")=="render"&&Read(z,"custom/sub.bin")=="keep","model attires render and unknown payload untouched");
        Assert(Read(z,"old.wav")=="voice","old referenced media bytes preserved");
    }
    Assert(File.ReadAllText(Path.Combine(dir,"manifest.txt"))==m,"native mod folder in sync");
    using(var z=ZipFile.OpenRead(share))
    {
        using var e=z.GetEntry("laredo.svrmod")!.Open();using var f=File.OpenRead(mod);
        Assert(SHA256.HashData(e).SequenceEqual(SHA256.HashData(f))&&Read(z,"HD/a.dds")=="hd","share package in sync");
    }
    var saved=Path.Combine(root,"saved.svrmod");File.Copy(mod,saved);string h=Hash(mod);
    ExportMedia.Apply(new JsonObject{["command"]="save_existing_superstar",["mod_id"]="laredo",["input_svrmod"]=mod},new JsonObject{["svrmod"]=saved},c with {Song="",Moves="",Announcer="",Call="",Entrance="334"});
    Assert(Hash(mod)==h,"original imported SVRMOD unchanged");
    using(var z=ZipFile.OpenRead(saved))Assert(Read(z,"manifest.txt").Contains("entrance=334"),"saved project media update");
    try{ExportMedia.Apply(new JsonObject{["command"]="save_existing_superstar",["mod_id"]="laredo",["input_svrmod"]=mod},new JsonObject{["svrmod"]=mod},c);throw new Exception("expected failure");}catch(InvalidDataException){Assert(Hash(mod)==h,"same input output rejected");}
    var bad=Path.Combine(root,"bad.txt");Write(bad,"0x001=3");try{(c with {Moves=bad}).Validate();throw new Exception("expected failure");}catch(InvalidDataException){Assert(true,"malformed move rejected");}
    try{ExportMedia.Apply(req,new JsonObject{["svrmod"]=mod,["out"]=dir,["share_zip"]=Path.Combine(root,"absent.zip")},c);throw new Exception("expected failure");}catch(InvalidDataException){Assert(Hash(mod)==h,"failed staging leaves original output intact");}
    // Test real Harmony detour against the same Worker.Run signature and result shape.
    var worker=new DummyWorker(saved);
    MediaHook.Install(typeof(DummyWorker).GetMethod(nameof(DummyWorker.Run))!);
    var store=new DraftStore(Path.Combine(root,"drafts"));var scope=new Scope("import:"+mod,"laredo","",mod);
    var draft=new Draft(Entrance:"335",Song:store.Capture(scope.Key,song));store.Save(scope.Key,draft);
    File.Delete(song);Assert(store.Load(scope.Key)==draft&&File.Exists(draft.Song),"draft and cached media survive restart and source deletion");
    MediaHook.Set(scope,store.Load(scope.Key));
    var rr=worker.Run(new JsonObject{["command"]="save_existing_superstar",["mod_id"]="laredo",["input_svrmod"]=mod});
    Assert(rr["forge_media"]?.ToString()=="ok","integrated Worker.Run hook success");
    using(var z=ZipFile.OpenRead(saved))Assert(Read(z,"manifest.txt").Contains("entrance=335"),"hook exported correct entry");
    var rr2=worker.Run(new JsonObject{["command"]="save_existing_superstar",["mod_id"]="laredo",["input_svrmod"]=mod});
    Assert(rr2["forge_media"]?.ToString()=="ok"&&store.Load(scope.Key)==draft,"second save retains draft and media");
    Assert(!scope.Matches(new JsonObject{["command"]="save_existing_superstar",["mod_id"]="laredo",["input_svrmod"]=saved}),"different imported file unaffected");
    var picture=Path.Combine(root,"photo.png");Write(picture,"test image");
    var reqRender=new JsonObject{["command"]="port",["mod_id"]="laredo kid",["id"]="source-one"};
    var newScope=new Scope("source-one","laredo kid","source-one","");
    var renderDraft=new Draft(Render:picture);
    renderDraft.Choice(newScope.ModId).Validate();
    Assert(newScope.Matches(reqRender),"real mod IDs with spaces supported");
    DraftRequest.AddRenders(reqRender,renderDraft);
    Assert(reqRender["command"]?.ToString()=="port_project"&&reqRender["portrait_path"]?.ToString()==picture&&reqRender["extra_attires"] is JsonArray,"new port uses native project render route");
    var impRender=new JsonObject{["command"]="save_existing_superstar"};
    DraftRequest.AddRenders(impRender,renderDraft with{Full=picture,Small=picture});
    Assert(impRender["portrait_path"]?.ToString()==picture&&impRender["render_full_path"]?.ToString()==picture&&impRender["render_small_path"]?.ToString()==picture,"all imported render paths passed to native editor");
    var imported=DraftStore.Existing(saved);
    Assert(imported.ContainsKey("song")&&imported.ContainsKey("render.dds")&&imported.ContainsKey("attire2_name"),"reopened archive displays stored media and render");
    // Synthetic EPAC/EPK8 banks matching the real game's directory format.
    string game=Path.Combine(root,"entrance-game"),evt=Path.Combine(game,"pac","evt");Directory.CreateDirectory(evt);
    byte[] Evp(string name,bool bpe=false)
    {
        var data=new byte[100];System.Text.Encoding.ASCII.GetBytes(name).CopyTo(data,0x22);
        if(!bpe)return data;
        using var ms=new MemoryStream();using var wr=new BinaryWriter(ms);
        wr.Write("BPE "u8);wr.Write(0x100);wr.Write(data.Length+5);wr.Write(data.Length);
        wr.Write(new byte[]{255,128,254});wr.Write((ushort)data.Length);wr.Write(data);return ms.ToArray();
    }
    void Bank(string file,int id,string name,bool wide)
    {
        var b=new byte[0x4800];System.Text.Encoding.ASCII.GetBytes(wide?"EPK8":"EPAC").CopyTo(b,0);
        System.Text.Encoding.ASCII.GetBytes("EVP ").CopyTo(b,0x800);
        b[0x804]=(byte)(wide?4:3);b[0x806]=(byte)(wide?1:0);
        System.Text.Encoding.ASCII.GetBytes(id.ToString()).CopyTo(b,0x80c);
        b[0x80c+(wide?8:4)+4]=1;Evp(name,wide).CopyTo(b,0x4000);File.WriteAllBytes(file,b);
    }
    Bank(Path.Combine(evt,"nyujyo1.pac"),139,"JOHN CENA",false);
    Bank(Path.Combine(evt,"nyujyo2.pac"),140,"RANDY ORTON",true);
    Bank(Path.Combine(evt,"winning1.pac"),141,"VICTORY",false);
    var pack=Path.Combine(game,"Mods","Moves","Custom Entrance");Directory.CreateDirectory(pack);
    File.WriteAllBytes(Path.Combine(pack,"entrance.bin"),Evp("CUSTOM MOTION",true));
    Write(Path.Combine(pack,"pack.txt"),"pacentry pac/evt/nyujyo.pac EVP 1500 entrance.bin\n");
    var disabled=Path.Combine(game,"Mods","Moves","Disabled");Directory.CreateDirectory(disabled);
    Write(Path.Combine(disabled,"disabled"),"");Write(Path.Combine(disabled,"pack.txt"),"pacentry pac/evt/nyujyo.pac EVP 1501 entrance.bin\n");
    File.Copy(Path.Combine(pack,"entrance.bin"),Path.Combine(disabled,"entrance.bin"));
    var catalog=EntranceCatalog.Load(game);
    Assert(catalog.Count==3&&catalog.Any(x=>x.Id==139&&x.Name=="JOHN CENA")&&catalog.Any(x=>x.Id==140&&x.Name=="RANDY ORTON")&&catalog.Any(x=>x.Id==1500&&x.From=="Custom Entrance"),"entrance catalog reads EPAC, compressed EPK8, and enabled move packs only");
    Assert(EntranceCatalog.Filter(catalog,"orton").Single().Id==140&&EntranceCatalog.Filter(catalog,"1500").Single().Name=="CUSTOM MOTION","entrance search by name and actual ID");
    var savedMotion=draft with{Entrance=catalog.Single(x=>x.Id==140).Id.ToString()};store.Save(scope.Key,savedMotion);
    Assert(store.Load(scope.Key).Entrance=="140"&&store.Load(scope.Key).Song==draft.Song,"chosen entrance persists without changing existing music");
    Assert(EntranceCatalog.Load(Path.Combine(root,"absent")).Count==0,"missing game folder does not invent entrances");
    string nativeGame=Path.Combine(root,"native-game"),pacFolder=Path.Combine(nativeGame,"pac","ch"),nativeOut=Path.Combine(root,"native-out");
    Directory.CreateDirectory(pacFolder);Directory.CreateDirectory(nativeOut);
    byte[] Pac(params int[] attires)
    {
        byte[] h=new byte[0x4000];"EPK8"u8.CopyTo(h);"EMD "u8.CopyTo(h.AsSpan(0x800));
        h[0x804]=(byte)(attires.Length*4);h[0x806]=1;
        for(int i=0;i<attires.Length;i++){System.Text.Encoding.ASCII.GetBytes("000160"+attires[i]+"2").CopyTo(h,0x80c+16*i);h[0x818+16*i]=1;}
        return h;
    }
    File.WriteAllBytes(Path.Combine(pacFolder,"ch160.pac"),Pac(0));
    var nr=new JsonObject{["command"]="port",["game"]=nativeGame,["out"]=nativeOut,["base"]=160,["height_cm"]=195.0,["weight_kg"]=112.0,["moving_hair"]=true};
    var originalNative=nr.DeepClone().AsObject();
    CleanExport.BeforeRun(nr);
    Assert(nr["out"]!.ToString()!=nativeOut&&nr["template"]!.ToString()==Path.Combine(pacFolder,"ch160.pac"),"fresh native output and exact selected template");
    Assert(new[]{"base","height_cm","weight_kg","moving_hair"}.All(k=>JsonNode.DeepEquals(nr[k],originalNative[k])),"native user parameters unchanged");
    var second=originalNative.DeepClone().AsObject();CleanExport.BeforeRun(second);
    Assert(nr["out"]!.ToString()!=second["out"]!.ToString(),"second conversion cannot reuse first output");
    var missingTemplate=originalNative.DeepClone().AsObject();missingTemplate["base"]=145;
    try{CleanExport.BeforeRun(missingTemplate);throw new Exception("missing template should fail");}catch(FileNotFoundException){Assert(true,"missing selected PAC does not silently fall back");}
    using(var stream=new MemoryStream(Pac(0)))Assert(CleanExport.Mask(stream)==1,"one actual ring attire");
    using(var stream=new MemoryStream(Pac(0,1,2,3)))Assert(CleanExport.Mask(stream)==15,"four actual ring attires");
    var testArchive=Path.Combine(root,"native-mask.svrmod");
    using(var z=ZipFile.Open(testArchive,ZipArchiveMode.Create)){Entry(z,"manifest.txt","type=superstar\nid=test\nbase=160\n");using var f=z.CreateEntry("ch.pac").Open();f.Write(Pac(0));}
    Assert(CleanExport.Inspect(testArchive)==(160,1),"actual archive mask equals selected single attire");
    CleanExport.Check(nr,new JsonObject{["ok"]=true,["svrmod"]=testArchive});
    nr["extra_attires"]=new JsonArray(new JsonObject{["slot"]=2});
    try{CleanExport.Check(nr,new JsonObject{["ok"]=true,["svrmod"]=testArchive});throw new Exception("expected missing attire");}catch(InvalidDataException){Assert(true,"missing selected attire rejected");}
    string ss=Path.Combine(nativeGame,"Mods","Superstars"),ov=Path.Combine(nativeGame,"Mods","SuperstarOverlay");
    Directory.CreateDirectory(ss);Directory.CreateDirectory(ov);Write(Path.Combine(ss,"keys.txt"),"test\t401\nother\t402\n");
    Write(Path.Combine(ov,"ch401.pac.src"),"old");Write(Path.Combine(ov,"ch402.pac.src"),"other");Write(Path.Combine(ov,"ch401.pac"),"model");
    Assert(CleanExport.Invalidate(nativeGame,"test")==2&&!File.Exists(Path.Combine(ov,"ch401.pac.src"))&&File.Exists(Path.Combine(ov,"ch402.pac.src"))&&!File.Exists(Path.Combine(ov,"ch401.pac"))&&Directory.EnumerateFiles(Path.Combine(nativeGame,"Mods","_forge_overlay_backup"),"ch401.pac",SearchOption.AllDirectories).Count()==1,"only selected generated overlay and stamp backed up");
    var captureScope=new Scope("native-test","test","source-test","");
    var captureDraft=new Draft(Song:song);
    MediaHook.Set(captureScope,captureDraft);
    var requestDictionary=new Dictionary<string,object?>{{"command","port"},{"mod_id","test"},{"id","source-test"},{"base",160}};
    MediaHook.CapturePort(requestDictionary);
    Assert(requestDictionary.ContainsKey("forge_draft")&&(int)requestDictionary["base"]! ==160,"media captured without replacing base");
    MediaHook.Set(null,null);
    Console.WriteLine(count+" tests passed.");
}
finally{Directory.Delete(root,true);}

public sealed class DummyWorker(string path)
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public JsonObject Run(JsonObject request)=>new(){["ok"]=true,["svrmod"]=path};
}
