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
    Console.WriteLine(count+" tests passed.");
}
finally{Directory.Delete(root,true);}

public sealed class DummyWorker(string path)
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public JsonObject Run(JsonObject request)=>new(){["ok"]=true,["svrmod"]=path};
}
