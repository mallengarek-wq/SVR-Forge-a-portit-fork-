using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using HarmonyLib;
using Forge.Media;

public static class StartupHook
{
    public static void Initialize()
    {
        try
        {
            AssemblyLoadContext.Default.Resolving += Resolve;
            Start();
        }
        catch(Exception ex){Log("Startup failure: "+ex);}
    }
    static Assembly? Resolve(AssemblyLoadContext context,AssemblyName name)
    {
        if(name.Name!="0Harmony")return null;
        var p=Path.Combine(AppContext.BaseDirectory,"0Harmony.dll");
        return File.Exists(p)?context.LoadFromAssemblyPath(p):null;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Start()
    {
        if(Environment.GetEnvironmentVariable("FORGE_MEDIA_DISABLED")=="1")return;
        var engine=Assembly.Load("PortIT.Engine");
        var worker=engine.GetType("PortIT.Engine.Worker",true)!;
        var method=worker.GetMethod("Run",BindingFlags.Public|BindingFlags.Instance,null,[typeof(JsonObject)],null);
        if(method==null||method.ReturnType!=typeof(JsonObject))throw new InvalidOperationException("Unsupported custom engine.");
        MediaHook.Install(method);
        MediaWindow.Register();
        Log("V20.6 media integration ready.");
    }
    internal static void Log(string message)
    {
        try
        {
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PortIT");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir,"forge-media.log"),DateTime.Now.ToString("s")+" "+message+Environment.NewLine);
        }catch{}
    }
}

public static class MediaHook
{
    static readonly object Gate=new();
    static Choice? pending;
    static bool running;
    public static event Action? Changed;
    public static Choice? Pending{get{lock(Gate)return pending;}}
    public static void Arm(Choice? choice)
    {
        lock(Gate){if(running)throw new InvalidOperationException("Aguarde a operação atual terminar antes de alterar a mídia.");pending=choice;}
        Changed?.Invoke();
    }
    public static void ClearIfIdle()
    {
        lock(Gate){if(running)return;pending=null;}
        Changed?.Invoke();
    }
    public static void Install(MethodInfo method)
    {
        var h=new Harmony("svrforge.v20.media");
        h.Patch(method,prefix:new HarmonyMethod(typeof(MediaHook),nameof(Before)),
            postfix:new HarmonyMethod(typeof(MediaHook),nameof(After)),
            finalizer:new HarmonyMethod(typeof(MediaHook),nameof(Finish)));
    }
    public static void Before(JsonObject __0,out Choice? __state)
    {
        __state=null;
        lock(Gate)
        {
            if(!running&&pending!=null&&ExportMedia.IsTarget(__0,pending)){running=true;__state=pending;}
        }
    }
    public static void After(JsonObject __0,JsonObject __result,Choice? __state)
    {
        if(__state==null)return;
        try
        {
            if(__result["ok"]?.GetValue<bool>()!=true)return;
            ExportMedia.Apply(__0,__result,__state);
            if(__result["report"] is JsonArray arr)arr.Add("SvR Forge: entrada e mídia incorporadas ao pacote.");
            __result["forge_media"]="ok";
            lock(Gate){if(ReferenceEquals(pending,__state))pending=null;}
            StartupHook.Log("Media saved for "+__state.ModId);
        }
        catch(Exception ex)
        {
            StartupHook.Log(ex.ToString());
            __result["ok"]=false;
            __result["error"]="A conversão original terminou, mas a mídia não foi incorporada: "+ex.Message+" O pacote sem as novas mídias foi preservado.";
        }
        finally {lock(Gate)running=false;Changed?.Invoke();}
    }
    public static Exception? Finish(Exception? __exception,Choice? __state)
    {
        if(__state!=null&&__exception!=null){lock(Gate)running=false;Changed?.Invoke();}
        return __exception;
    }
}

internal static class MediaWindow
{
    static readonly ConditionalWeakTable<Window,object> Seen=new();
    const BindingFlags F=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static T? Field<T>(Window w,string name) where T:class=>w.GetType().GetField(name,F)?.GetValue(w) as T;
    public static void Register()
    {
        Control.LoadedEvent.AddClassHandler<Control>((control,e)=>
        {
            var w=control as Window??TopLevel.GetTopLevel(control) as Window;
            if(w==null||w.GetType().FullName!="PortIT.MainWindow"||Seen.TryGetValue(w,out _))return;
            Seen.Add(w,new object());
            Dispatcher.UIThread.Post(()=>{try{Install(w);}catch(Exception ex){StartupHook.Log("UI: "+ex);}},DispatcherPriority.Background);
        });
    }
    static void Install(Window w)
    {
        // Reuse only the retired Discord button; the original controls, including
        // all 3D viewers and their events, remain exactly where the author placed them.
        var button=Field<Button>(w,"DiscordButton")??throw new InvalidOperationException("Original media button anchor absent.");
        void Refresh()
        {
            var c=MediaHook.Pending;
            button.Content=c==null?"Entrada e mídia":"Mídia · "+c.ModId;
            ToolTip.SetTip(button,c==null?"Música, Titantron, entrada, moveset e anunciador":"Configuração armada para o próximo port/salvamento deste ID.");
        }
        Action refresh=()=>Dispatcher.UIThread.Post(Refresh);
        MediaHook.Changed+=refresh;
        w.Closed+=(_,_)=>MediaHook.Changed-=refresh;
        Refresh();button.IsEnabled=true;
        button.Click+=async (_,_)=>{try{await Open(w);}catch(Exception ex){StartupHook.Log(ex.ToString());}};
        if(Field<ListBox>(w,"WrestlerList") is ListBox list)list.SelectionChanged+=(_,_)=>MediaHook.ClearIfIdle();
        if(Field<TextBox>(w,"SourceBox") is TextBox src)src.TextChanged+=(_,_)=>MediaHook.ClearIfIdle();
        if(Field<Button>(w,"OpenSvrmodButton") is Button open)open.Click+=(_,_)=>MediaHook.ClearIfIdle();
        if(Field<Button>(w,"CloseSvrmodButton") is Button close)close.Click+=(_,_)=>MediaHook.ClearIfIdle();
    }
    static async Task Open(Window owner)
    {
        bool imported=Field<Control>(owner,"ImportedEditPanel")?.IsVisible==true;
        var idBox=Field<TextBox>(owner,imported?"ImportedModIdBox":"ModIdBox");
        var id=idBox?.Text?.Trim()??"";
        var previous=MediaHook.Pending;
        if(previous?.ModId!=id)previous=null;
        var w=new Window
        {
            Title="SvR Forge · Entrada e mídia",Width=720,Height=650,MinWidth=440,MinHeight=360,
            WindowStartupLocation=WindowStartupLocation.CenterOwner
        };
        var root=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),Margin=new Thickness(18)};
        var head=new StackPanel{Spacing=4};
        head.Children.Add(new TextBlock{Text="Entrada completa",FontSize=23,FontWeight=FontWeight.SemiBold});
        head.Children.Add(new TextBlock{Text="Mídias incorporadas durante Converter ou Salvar SVRMOD. Campos vazios mantêm o conteúdo original.",TextWrapping=TextWrapping.Wrap,Opacity=.8});
        root.Children.Add(head);
        var content=new StackPanel{Spacing=10,Margin=new Thickness(0,14,0,10)};
        TextBlock Caption(string t)=>new(){Text=t,FontWeight=FontWeight.SemiBold};
        TextBox TextField(string label,string text,string hint)
        {
            content.Children.Add(Caption(label));
            var box=new TextBox{Text=text,Watermark=hint};content.Children.Add(box);return box;
        }
        TextBox FileField(string label,string path,string[] patterns)
        {
            content.Children.Add(Caption(label));
            var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,8,Auto,6,Auto")};
            var box=new TextBox{Text=path,Watermark="Manter original",IsReadOnly=true};
            var choose=new Button{Content="Selecionar…"};var clear=new Button{Content="Limpar"};
            choose.Click+=async (_,_)=>{
                var files=await w.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{AllowMultiple=false,Title=label,FileTypeFilter=[new FilePickerFileType(label){Patterns=patterns}]});
                if(files.Count>0)box.Text=files[0].TryGetLocalPath()??"";
            };
            clear.Click+=(_,_)=>box.Text="";
            Grid.SetColumn(choose,2);Grid.SetColumn(clear,4);row.Children.Add(box);row.Children.Add(choose);row.Children.Add(clear);content.Children.Add(row);return box;
        }
        var modId=TextField("ID do personagem / mod",id,"Preencha o mesmo ID no editor principal");
        modId.IsReadOnly=true;
        var song=FileField("Música de entrada",previous?.Song??"",["*.mp3","*.wav","*.m4a","*.aac","*.flac","*.wma","*.ogg"]);
        var music=TextField("OU música nativa (ID 1–253)",previous?.Music??"","Manter original");
        var movie=FileField("Vídeo de entrada — Titantron + Minitron (Bink/MP4 320 × 320 já preparado)",previous?.Movie??"",["*.bik","*.mp4"]);
        var titan=TextField("OU Titantron nativo (ID conhecido)",previous?.Titantron??"","Manter original");
        var entrance=TextField("Movimento de entrada (ID conhecido)",previous?.Entrance??"","Manter a entrada-base");
        var moves=FileField("Moveset personalizado — arquivo moves.txt",previous?.Moves??"",["*.txt"]);
        var voice=FileField("Gravação do anunciador",previous?.Voice??"",["*.mp3","*.wav","*.m4a","*.aac","*.flac","*.wma","*.ogg"]);
        var announcer=TextField("OU código nativo do anunciador",previous?.Announcer??"","Ex.: JEFFHARDY");
        var call=TextField("Apelido do anunciador (ID 0–83)",previous?.Call??"","Manter original");
        content.Children.Add(new TextBlock{Text="A conversão de vídeo para o formato do jogo não está incluída. Use o arquivo já preparado; o suporte a MP4 depende da versão do PC Port. IDs de entrada/anunciador devem existir no jogo.",TextWrapping=TextWrapping.Wrap,Opacity=.75,FontSize=12});
        var err=new TextBlock{Text="",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.OrangeRed};
        content.Children.Add(err);
        var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        Grid.SetRow(scroll,1);root.Children.Add(scroll);
        var bar=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Content="Cancelar",Margin=new Thickness(4)};
        var reset=new Button{Content="Desativar mídia pendente",Margin=new Thickness(4)};
        var apply=new Button{Content="Aplicar ao próximo port",Margin=new Thickness(4)};apply.Classes.Add("accent");
        string S(TextBox t)=>t.Text?.Trim()??"";
        apply.Click+=(_,_)=>{
            try{
                var choice=new Choice(S(modId),S(song),S(movie),S(voice),S(moves),S(entrance),S(music),S(titan),S(announcer).ToUpperInvariant(),S(call));
                choice.Validate();if(!choice.Any)throw new InvalidDataException("Selecione pelo menos uma configuração.");
                MediaHook.Arm(choice);w.Close();
            }catch(Exception ex){err.Text=ex.Message;}
        };
        cancel.Click+=(_,_)=>w.Close();
        reset.Click+=(_,_)=>{try{MediaHook.Arm(null);w.Close();}catch(Exception ex){err.Text=ex.Message;}};
        if(id.Length==0){apply.IsEnabled=false;err.Text="Preencha o ID do mod na janela principal e abra este painel novamente.";}
        bar.Children.Add(cancel);bar.Children.Add(reset);bar.Children.Add(apply);
        Grid.SetRow(bar,2);root.Children.Add(bar);w.Content=root;await w.ShowDialog(owner);
    }
}
