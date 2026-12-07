using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Forge.Media;

public sealed partial class ProjectBar
{
    readonly Window w;
    readonly DraftStore store;
    readonly Dictionary<string,string> existing=new(StringComparer.OrdinalIgnoreCase);
    readonly List<Button> controls=new();
    Scope? scope;
    Draft draft=new();
    TextBlock song=null!,movie=null!,render=null!,status=null!,context=null!;
    Button full=null!,small=null!,install=null!;
    readonly Dictionary<string,(string Archive,string Hd)> exported=new(StringComparer.OrdinalIgnoreCase);
    DispatcherTimer? timer;
    bool loading;
    static readonly string[] Audio=["*.mp3","*.wav","*.m4a","*.aac","*.flac","*.wma","*.ogg"];
    static readonly string[] Images=["*.png","*.jpg","*.jpeg","*.webp","*.bmp"];
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static object? Read(object o,string n)=>o.GetType().GetField(n,F)?.GetValue(o)??o.GetType().GetProperty(n,F)?.GetValue(o);
    T Field<T>(string n) where T:Control=>Read(w,n) as T??throw new InvalidOperationException("Campo ausente: "+n);
    string Txt(string n)=>Field<TextBox>(n).Text?.Trim()??"";
    public ProjectBar(Window window,string? root=null){w=window;store=new(root??DraftStore.DefaultRoot);}
    static TextBlock Text(string t,double size=12,bool strong=false)=>new(){Text=t,FontSize=size,FontWeight=strong?FontWeight.SemiBold:FontWeight.Normal,TextWrapping=TextWrapping.Wrap};
    Button MakeButton(string label,Func<Task> action)
    {
        var b=new Button{Content=label,Margin=new Thickness(2),Padding=new Thickness(9,5)};
        b.Click+=async (_,_)=>{try{await action();}catch(Exception e){status.Text=e.Message;StartupHook.Log(e.ToString());}};
        controls.Add(b);return b;
    }
    public void Install()
    {
        foreach(var n in new[]{"RenderPathBox","RenderBrowseButton","RenderPreviewImage","ImportedRenderMainBrowseButton","ImportedRenderFullBrowseButton","ImportedRenderSmallBrowseButton","ImportedRenderFullPathBox","ImportedRenderSmallPathBox","ImportedEditPanel","ImportedModIdBox","ModIdBox","WrestlerList","PortButton","SaveSvrmodButton","DiscordButton","Busy"})Field<Control>(n);
        if(w.Content is not Grid root||root.RowDefinitions.Count!=3)throw new InvalidOperationException("Estrutura base inesperada; layout original preservado.");
        var orig=root.Children.ToArray();var rows=root.RowDefinitions;var positions=orig.ToDictionary(x=>x,x=>Grid.GetRow(x));
        var block=new Border{Classes={"panel"},Margin=new Thickness(12,5,12,0),Padding=new Thickness(10,6)};
        try
        {
            var panel=new StackPanel{Spacing=3};
            var h=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,*,Auto")};
            h.Children.Add(Text("MÍDIAS E RENDER",13,true));
            context=Text("Selecione um personagem ou abra um SVRMOD",11);context.Margin=new Thickness(14,0,4,0);Grid.SetColumn(context,1);h.Children.Add(context);
            var more=MakeButton("Mais opções",Advanced);Grid.SetColumn(more,2);h.Children.Add(more);panel.Children.Add(h);
            var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,8,*,8,*")};
            Control Group(string label,out TextBlock value,Func<Task> choose,Func<Task> clear)
            {
                var p=new StackPanel{Spacing=2};
                p.Children.Add(Text(label,12,true));value=Text("Manter original",11);value.MaxLines=1;value.TextTrimming=TextTrimming.CharacterEllipsis;p.Children.Add(value);
                var a=new WrapPanel{Orientation=Orientation.Horizontal};a.Children.Add(MakeButton("Selecionar",choose));a.Children.Add(MakeButton("Manter original",clear));p.Children.Add(a);return p;
            }
            var m=Group("Música de entrada",out song,()=>Pick("Música de entrada",Audio,"song"),()=>Clear("song"));row.Children.Add(m);
            var v=Group("Vídeo de entrada",out movie,()=>Pick("Titantron / Minitron",["*.bik","*.mp4"],"movie"),()=>Clear("movie"));Grid.SetColumn(v,2);row.Children.Add(v);
            var r=Group("Foto de render",out render,()=>Pick("Foto principal",Images,"render"),()=>Clear("render"));Grid.SetColumn(r,4);row.Children.Add(r);panel.Children.Add(row);
            var bottom=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto")};
            status=Text("As escolhas são salvas automaticamente. Use Converter ou Salvar SVRMOD para gravá-las no arquivo.",11);bottom.Children.Add(status);
            var extra=new WrapPanel{Orientation=Orientation.Horizontal};
            full=MakeButton("Foto corpo",()=>Pick("Render corpo",Images,"full"));small=MakeButton("Foto busto",()=>Pick("Render busto",Images,"small"));
            extra.Children.Add(full);extra.Children.Add(small);
            install=MakeButton("Instalar SVRMOD salvo",InstallCurrent);install.Classes.Add("accent");extra.Children.Add(install);Grid.SetColumn(extra,1);bottom.Children.Add(extra);panel.Children.Add(bottom);
            block.Child=panel;root.RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto");
            foreach(var x in orig){int n=positions[x];if(n>=1)Grid.SetRow(x,n+1);}
            Grid.SetRow(block,1);root.Children.Add(block);
            var shortcut=Field<Button>("DiscordButton");shortcut.Content="Entrada e mídia";shortcut.Click+=async (_,_)=>{try{await Advanced();}catch(Exception ex){status.Text=ex.Message;}};
            MediaHook.Changed+=OnExport;MediaHook.Exported+=OnSaved;MediaHook.RefreshUI=Refresh;MediaHook.CaptureUI=CaptureRequest;w.Closed+=OnClose;
            timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};timer.Tick+=(_,_)=>{try{Refresh();}catch(Exception ex){status.Text=ex.Message;StartupHook.Log("Refresh: "+ex.Message);}};
            Refresh();timer.Start();
            StartupHook.Log("Persistent project bar installed");
        }
        catch
        {
            timer?.Stop();MediaHook.Changed-=OnExport;MediaHook.Exported-=OnSaved;MediaHook.RefreshUI=null;MediaHook.CaptureUI=null;w.Closed-=OnClose;
            root.Children.Remove(block);root.RowDefinitions=rows;foreach(var x in orig)Grid.SetRow(x,positions[x]);throw;
        }
    }
    void CaptureRequest(Dictionary<string,object?> req)
    {
        string S(string k)=>req.TryGetValue(k,out var v)?v?.ToString()??"":"";
        string cmd=S("command"),id=S("mod_id");
        if(scope==null||!scope.ModId.Equals(id,StringComparison.OrdinalIgnoreCase))return;
        if(cmd=="save_existing_superstar")
        {
            if(scope.Input.Length==0||S("input_svrmod").Length==0||!Path.GetFullPath(scope.Input).Equals(Path.GetFullPath(S("input_svrmod")),StringComparison.OrdinalIgnoreCase))return;
        }
        else
        {
            if(scope.Input.Length>0)return;
            var style=Field<ComboBox>("StyleBox").SelectedItem;
            if(style!=null&&int.TryParse(Read(style,"Base")?.ToString(),out int selected)&&selected>=100&&selected<=321)
            {
                req["base"]=selected;
                string game=S("game");if(game.Length>0)req["template"]=Path.Combine(game,"pac","ch",$"ch{selected:000}.pac");
            }
            // The primary UI owns these options; pass the request snapshot to the worker.
            var hair=Field<ComboBox>("HairBox").SelectedItem;
            if(hair!=null)
            {
                string label=hair.ToString()??"";
                if(label.Contains("Off",StringComparison.OrdinalIgnoreCase)||label.Contains("Deslig",StringComparison.OrdinalIgnoreCase))req["moving_hair"]=false;
                else if(label.Contains("game",StringComparison.OrdinalIgnoreCase)||label.Contains("Gentle",StringComparison.OrdinalIgnoreCase)||label.Contains("Loose",StringComparison.OrdinalIgnoreCase)||label.Contains("jogo",StringComparison.OrdinalIgnoreCase)||label.Contains("suave",StringComparison.OrdinalIgnoreCase)||label.Contains("solto",StringComparison.OrdinalIgnoreCase))
                    req["moving_hair"]=true;
            }
        }
        req["forge_draft"]=System.Text.Json.JsonSerializer.SerializeToNode(new MediaHook.Job(scope,draft));
    }
    void OnSaved(string key,string archive,string hd)=>Dispatcher.UIThread.Post(()=>{
        if(File.Exists(archive)){exported[key]=(archive,hd);Refresh();}
    });
    async Task InstallCurrent()
    {
        var s=scope??throw new InvalidOperationException("Selecione o personagem.");
        if(!exported.TryGetValue(s.Key,out var item)||!File.Exists(item.Archive))throw new InvalidOperationException("Converta ou salve o projeto com as mídias antes de instalar.");
        string game=Txt("GameBox");
        var dialog=new Window{Title="Instalar personagem",Width=500,Height=210,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var p=new StackPanel{Margin=new Thickness(16),Spacing=12};
        p.Children.Add(Text("Instalar "+s.ModId+" como superstar",16,true));
        p.Children.Add(Text("O jogo deve estar fechado. A versão anterior será guardada pelo instalador nativo. O arquivo usado é "+Path.GetFileName(item.Archive)));
        var a=new Button{Content="Instalar",Classes={"accent"}};
        var b=new Button{Content="Cancelar"};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={a,b}};p.Children.Add(buttons);
        a.Click+=(_,_)=>dialog.Close(true);b.Click+=(_,_)=>dialog.Close(false);
        dialog.Content=p;if(!await dialog.ShowDialog<bool>(w))return;
        loading=true;Refresh();
        try
        {
            var dest=await Task.Run(()=>InstallSaved.Run(item.Archive,game,item.Hd));
            status.Text="Instalado e conferido: "+dest+". Abra o jogo novamente.";
        }
        finally{loading=false;Refresh();}
    }
    void OnExport(string s)=>Dispatcher.UIThread.Post(()=>{status.Text=s;});
    void OnClose(object? s,EventArgs e){timer?.Stop();MediaHook.Changed-=OnExport;MediaHook.Exported-=OnSaved;MediaHook.RefreshUI=null;MediaHook.CaptureUI=null;MediaHook.Set(null,null);}
    Scope? Current()
    {
        var input=Read(w,"importedSvrmod") as string??"";
        if(Field<Control>("ImportedEditPanel").IsVisible&&input.Length>0)
        {
            var id=Txt("ImportedModIdBox");if(id.Length==0)return null;
            return new("svrmod:"+Path.GetFullPath(input),id,"",input);
        }
        var chosen=Read(w,"chosen");if(chosen==null)return null;
        string source=Read(chosen,"Id")?.ToString()??"",mod=Txt("ModIdBox");
        if(source.Length==0||mod.Length==0)return null;
        return new("source:"+source+"|"+(Read(w,"loadedSourcePath")?.ToString()??"")+"|"+mod,mod,source,"");
    }
    public void Refresh()
    {
        var next=Current();
        bool newKey=!StringComparer.OrdinalIgnoreCase.Equals(scope?.Key,next?.Key);
        if(newKey)
        {
            MediaHook.Set(null,null);existing.Clear();scope=next;draft=new();
            if(scope!=null)
            {
                draft=store.Load(scope.Key);
                foreach(var kv in DraftStore.Existing(scope.Input))existing[kv.Key]=kv.Value;
            }
            status.Text=scope==null?"Selecione um personagem e preencha seu ID.":"Rascunho carregado. Converter ou Salvar SVRMOD grava as alterações.";
        }
        else scope=next;
        if(scope!=null)MediaHook.Set(scope,draft);else MediaHook.Set(null,null);
        bool enabled=scope!=null&&!Field<Control>("Busy").IsVisible&&!loading;
        foreach(var b in controls)if(b.IsEnabled!=enabled)b.IsEnabled=enabled;
        full.IsVisible=small.IsVisible=scope?.Input.Length>0;
        install.IsEnabled=enabled&&scope!=null&&exported.TryGetValue(scope.Key,out var last)&&File.Exists(last.Archive);
        context.Text=scope==null?"Selecione um personagem / SVRMOD":scope.ModId+(scope.Input.Length>0?" · edição de SVRMOD":" · novo port");
        string Existing(string k,string alternate="")
        {if(existing.TryGetValue(k,out var v))return "No SVRMOD: "+v;if(alternate.Length>0&&existing.TryGetValue(alternate,out v))return "No SVRMOD: ID "+v;return "Manter original";}
        song.Text=draft.Song.Length>0?Path.GetFileName(draft.Song):draft.Music.Length>0?"ID "+draft.Music:Existing("song","music");
        movie.Text=draft.Movie.Length>0?Path.GetFileName(draft.Movie):draft.Titantron.Length>0?"ID "+draft.Titantron:Existing("movie","titantron");
        var nativeRender=Txt("RenderPathBox");var rp=draft.Render.Length>0?draft.Render:nativeRender;
        render.Text=rp.Length>0?Path.GetFileName(rp):Existing("render.dds");
        if(scope?.Input.Length>0)
        {
            full.Content=draft.Full.Length>0?"Corpo: "+Path.GetFileName(draft.Full):"Foto corpo";
            small.Content=draft.Small.Length>0?"Busto: "+Path.GetFileName(draft.Small):"Foto busto";
        }
    }
    async Task Pick(string title,string[] patterns,string kind)
    {
        var captured=scope??throw new InvalidOperationException("Selecione um projeto.");
        var chosen=await w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{AllowMultiple=false,Title=title,FileTypeFilter=[new FilePickerFileType(title){Patterns=patterns}]});
        if(chosen.Count==0)return;
        string path=chosen[0].TryGetLocalPath()??throw new InvalidDataException("Arquivo local necessário.");
        if(!patterns.Any(x=>x.EndsWith(Path.GetExtension(path),StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Extensão não suportada.");
        loading=true;Refresh();
        try
        {
            var saved=await Task.Run(()=>store.Capture(captured.Key,path));
            if(Current()?.Key!=captured.Key)throw new InvalidOperationException("O personagem mudou durante a seleção.");
            var next=kind switch{"song"=>draft with{Song=saved,Music=""},"movie"=>draft with{Movie=saved,Titantron=""},"render"=>draft with{Render=saved},"full"=>draft with{Full=saved},"small"=>draft with{Small=saved},_=>throw new InvalidOperationException()};
            Save(next);
        }
        finally{loading=false;Refresh();}
    }
    Task Clear(string kind)
    {
        var next=kind switch{"song"=>draft with{Song="",Music=""},"movie"=>draft with{Movie="",Titantron=""},"render"=>draft with{Render="",Full="",Small=""},_=>draft};
        if(kind=="render")
        {
            if(Txt("RenderPathBox")==draft.Render)Field<TextBox>("RenderPathBox").Text="";
            if(Txt("ImportedRenderFullPathBox")==draft.Full)Field<TextBox>("ImportedRenderFullPathBox").Text="";
            if(Txt("ImportedRenderSmallPathBox")==draft.Small)Field<TextBox>("ImportedRenderSmallPathBox").Text="";
        }
        Save(next);return Task.CompletedTask;
    }
    public void Save(Draft next)
    {
        var s=scope??throw new InvalidOperationException("Selecione um projeto.");
        next.Choice(s.ModId).Validate();
        store.Save(s.Key,next);draft=next;exported.Remove(s.Key);
        // Feed the original request builder as well, not just the worker detour.
        if(next.Render.Length>0)
        {
            Field<TextBox>("RenderPathBox").Text=next.Render;
            try{Field<Image>("RenderPreviewImage").Source=new Avalonia.Media.Imaging.Bitmap(next.Render);}catch(Exception ex){StartupHook.Log("Render preview: "+ex.Message);}
        }
        if(s.Input.Length>0)
        {
            if(next.Full.Length>0)Field<TextBox>("ImportedRenderFullPathBox").Text=next.Full;
            if(next.Small.Length>0)Field<TextBox>("ImportedRenderSmallPathBox").Text=next.Small;
        }
        MediaHook.Set(s,draft);
        status.Text="Rascunho salvo no disco. Use Converter ou Salvar SVRMOD.";
        Refresh();
    }
}
