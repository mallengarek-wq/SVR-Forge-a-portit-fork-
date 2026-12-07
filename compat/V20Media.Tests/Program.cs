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
    byte[] HairDds(bool mask,bool dark=false)
    {
        const int size=16;var b=new byte[128+16*16];using var ms=new MemoryStream(b);using var wr=new BinaryWriter(ms);
        wr.Write("DDS "u8);ms.Position=12;wr.Write(size);wr.Write(size);ms.Position=28;wr.Write(1);
        ms.Position=84;wr.Write("DXT5"u8);
        for(int i=0;i<16;i++){int o=128+i*16;b[o]=mask&&i<8?(byte)0:(byte)255;b[o+1]=b[o];ushort rgb=mask?(ushort)0xf81f:dark?(ushort)0x2104:(ushort)0xffff;b[o+8]=b[o+10]=(byte)rgb;b[o+9]=b[o+11]=(byte)(rgb>>8);}
        return b;
    }
    var uvHair=new double[]{0,0,1,0,1,1,0,1,.5,.5,.5,0};
    var rgbHair=Enumerable.Range(0,6).SelectMany(_=>new byte[]{42,38,34,255}).ToArray();
    var triHair=new int[]{0,1,2,0,2,3,0,4,5};
    var hp=new HairImport.Part(uvHair,rgbHair,triHair);
    var diffuse=HairDds(false);var normal=HairDds(true);
    var fixedHair=HairImport.Recover(diffuse,normal,[hp]);
    Assert(fixedHair!=null&&Enumerable.Range(0,16).All(i=>fixedHair.AsSpan(128+i*16,8).SequenceEqual(normal.AsSpan(128+i*16,8)))&&fixedHair[137]<100,"hair tint recovered and exact native alpha restored");
    Assert(HairImport.Recover(fixedHair!,normal,[hp])==null,"hair fix idempotent");
    Assert(HairImport.Recover(diffuse,normal,[hp with{RGBA=Enumerable.Repeat((byte)255,24).ToArray()}])==null,"intentional white hair untouched");
    Assert(HairImport.Recover(HairDds(false,true),normal,[hp])==null,"already colored hair untouched");
    Assert(HairImport.Recover(diffuse,HairDds(false),[hp])==null,"normal without coverage untouched");
    JsonObject Panel(string name,double zFront,double zBack,double yLo,double yHi,double x)
    {
        var pos=new JsonArray();var norm=new JsonArray();
        foreach(double z in new[]{zFront,zBack})
        {
            foreach(var (a,b) in new[]{(-x,yLo),(x,yLo),(x,yHi),(-x,yHi)})
            {
                pos.Add(new JsonArray(a,b,z));norm.Add(new JsonArray(0.0,0.0,z>0?1.0:-1.0));
            }
        }
        return new JsonObject{["name"]=name,["positions"]=pos,["normals"]=norm,["triangles"]=new JsonArray(new JsonArray(0,1,2),new JsonArray(0,2,3),new JsonArray(4,6,5),new JsonArray(4,7,6)),["uvs"]=new JsonArray(),["weights"]=new JsonArray(),["kind"]="gear"};
    }
    var bodyPanel=Panel("M_Body",1,-1,0,18,2);
    var topPanel=Panel("M_Tops",.95,-1.2,7,15,1.5);
    var skinSnapshot=bodyPanel.DeepClone();var shirtSnapshot=(JsonObject)topPanel.DeepClone();
    var layered=new JsonArray(bodyPanel,topPanel);
    Assert(GarmentClearance.Apply(layered,_=>{})==4&&topPanel["positions"]![0]![2]!.GetValue<double>()>1,"penetrating top lifted locally; back unchanged");
    Assert(JsonNode.DeepEquals(bodyPanel,skinSnapshot)&&JsonNode.DeepEquals(topPanel["triangles"],shirtSnapshot["triangles"])&&JsonNode.DeepEquals(topPanel["weights"],shirtSnapshot["weights"])&&JsonNode.DeepEquals(topPanel["uvs"],shirtSnapshot["uvs"]),"garment clearance preserves body, UVs, weights and topology");
    Assert(GarmentClearance.Apply(layered,_=>{})==0,"already repaired clothing unchanged");
    var clean=new JsonArray(bodyPanel.DeepClone(),Panel("M_Tops",1.2,-1.2,7,15,1.5));
    Assert(GarmentClearance.Apply(clean,_=>{})==0,"nonpenetrating top unchanged");
    var alphaTop=Panel("M_Tops",.95,-1.2,7,15,1.5);alphaTop["material"]=new JsonObject{["cutout"]=true};
    Assert(GarmentClearance.Apply(new JsonArray(bodyPanel.DeepClone(),alphaTop),_=>{})==0,"intentional transparent cloth untouched");
    // An actual request snapshot must follow the conversion, even when the
    // source reader has rewritten its id to a local extracted folder.
    var snapReq=new JsonObject{["command"]="save_existing_superstar",["mod_id"]="laredo",["input_svrmod"]=mod,["forge_draft"]=System.Text.Json.JsonSerializer.SerializeToNode(new MediaHook.Job(scope,draft with{Entrance:"336"}))};
    MediaHook.Set(null,null);
    Assert(worker.Run(snapReq)["forge_media"]?.ToString()=="ok"&&!snapReq.ContainsKey("forge_draft"),"request snapshot binds media even without global active state");
    using(var z=ZipFile.OpenRead(saved))Assert(Read(z,"manifest.txt").Contains("entrance=336"),"snapshot settings persist");
    var game2=Path.Combine(root,"game2");var ch=Path.Combine(game2,"pac","ch");Directory.CreateDirectory(ch);
    Write(Path.Combine(ch,"ch160.pac"),"template");Write(Path.Combine(ch,"ch145.pac"),"other");
    var rigReq=new JsonObject{["command"]="port_project",["base"]=160,["game"]=game2,["template"]=Path.Combine(ch,"ch145.pac"),["moving_hair"]=true,["hair_feel"]="natural"};
    var rig=ExportIntegrity.Prepare(rigReq);
    Assert(rig?.Base==160&&rig.Hair&&rig.Template.EndsWith("ch160.pac")&&rigReq["template"]!.ToString()==rig.Template,"Batista selection overrides stale Shawn Michaels template and carries hair settings");
    try{ExportIntegrity.Prepare(new JsonObject{["command"]="port",["base"]=139,["game"]=game2});throw new Exception("missing template accepted");}catch(FileNotFoundException){Assert(true,"missing selected skeleton rejected, no silent fallback");}
    byte[] PacMask(params int[] slots)
    {
        byte[] b=new byte[0x4800];System.Text.Encoding.ASCII.GetBytes("EPK8").CopyTo(b,0);System.Text.Encoding.ASCII.GetBytes("EMD ").CopyTo(b,0x800);
        b[0x804]=(byte)(slots.Length*4);
        for(int i=0;i<slots.Length;i++)System.Text.Encoding.ASCII.GetBytes("000160"+slots[i]+"2").CopyTo(b,0x80c+i*16);
        return b;
    }
    using(var one=new MemoryStream(PacMask(0)))Assert(ExportIntegrity.Mask(one)==1,"one genuine attire detected, not inherited stock count");
    using(var four=new MemoryStream(PacMask(0,1,2,3)))Assert(ExportIntegrity.Mask(four)==15,"four genuine attire entries recognized");
    var audited=Path.Combine(root,"audited.svrmod");
    using(var z=ZipFile.Open(audited,ZipArchiveMode.Create)){Entry(z,"manifest.txt","type=superstar\nid=batista-test\nbase=160\n");using var stream=z.CreateEntry("ch.pac").Open();stream.Write(PacMask(0));}
    Assert(ExportIntegrity.VerifyArchive(audited,160)==1,"one-attire export and base validated");
    try{ExportIntegrity.VerifyArchive(audited,145);throw new Exception("wrong base accepted");}catch(InvalidDataException){Assert(true,"mismatched skeleton manifest rejected");}
    var installed=Path.Combine(game2,"Mods","Superstars","laredo");var previous=Path.Combine(game2,"Mods","_portit_backup","laredo_20261207_100000");
    Directory.CreateDirectory(installed);Directory.CreateDirectory(previous);
    Write(Path.Combine(installed,"manifest.txt"),"type=superstar\nid=laredo\n");Write(Path.Combine(previous,"manifest.txt"),"type=superstar\nid=laredo\n");
    Write(Path.Combine(installed,".applied"),"song=Current Theme\nmovie=800\n");Write(Path.Combine(previous,".applied"),"song=Old Theme\nmovie=799\n");
    var history=ExportIntegrity.History(game2,"laredo");
    Assert(history.Length==4&&history.Contains("song=Old Theme")&&history.Contains("movie=800"),"recover old media assignments from same-mod backups");
    Write(Path.Combine(installed,".applied"),"music=11\n");
    ExportIntegrity.AfterInstall(new JsonObject{["installed"]=installed},history);
    Assert(File.ReadAllLines(Path.Combine(installed,".applied")).Length==5,"native reinstall retains prior media history and current entries");
    Console.WriteLine(count+" tests passed.");
}
finally{Directory.Delete(root,true);}

public sealed class DummyWorker(string path)
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    public JsonObject Run(JsonObject request)=>new(){["ok"]=true,["svrmod"]=path};
}
