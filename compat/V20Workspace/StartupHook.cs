using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;

public static class StartupHook
{
    static bool started;
    static readonly ConditionalWeakTable<Window, object> Seen = new();
    public static void Initialize()
    {
        if(started || Environment.GetEnvironmentVariable("FORGE_WORKSPACE_DISABLED")=="1")return;
        started=true;
        try
        {
            Control.LoadedEvent.AddClassHandler<Control>((c,e)=>
            {
                var w=c as Window??TopLevel.GetTopLevel(c) as Window;
                if(w==null||w.GetType().FullName!="PortIT.MainWindow"||Seen.TryGetValue(w,out _))return;
                Seen.Add(w,new object());
                Dispatcher.UIThread.Post(()=>
                {
                    try { Workspace.Install(w); }
                    catch(Exception ex) { Workspace.Log("Layout not applied; original retained: "+ex); }
                },DispatcherPriority.Background);
            });
        }
        catch(Exception ex){Workspace.Log("Startup: "+ex);}
    }
}

public sealed class Workspace
{
    readonly Window w;
    readonly List<Action> undo=new();
    readonly Dictionary<string,Control> fields=new(StringComparer.Ordinal);
    readonly List<Button> stepButtons=new();
    readonly Button[] slots=new Button[4];
    readonly HashSet<Control> resizedSlots=new();
    readonly Dictionary<int,(object Slot,Control Card)> liveSlots=new();
    readonly Dictionary<int,object> builtSlots=new();
    Grid root=null!, workspace=null!, center=null!;
    StackPanel settings=null!, actionHost=null!, attireHost=null!;
    Expander primary=null!, project=null!, body=null!, identity=null!, appearance=null!, detail=null!;
    TabControl workTabs=null!;
    ScrollViewer projectScroll=null!,settingsScroll=null!,originalScroll=null!;
    ComboBox builtPicker=null!;
    TextBlock summary=null!,stepHint=null!,slotHint=null!;
    DispatcherTimer? timer;
    string last="";
    int stage=0,selectedSlot=1;
    bool disposed, focusMode;
    GridLength leftWidth,rightWidth;
    Control left=null!,right=null!,splitLeft=null!,splitRight=null!;
    Button focusButton=null!,addShortcut=null!;
    static readonly string[] Names=["Origem","Personagem","Trajes e 3D","Entrada e mídia","Revisão","Exportação"];
    static readonly string[] Hints=[
        "Abra um modelo WWE 2K / AEW ou um SVRMOD existente. Escolha o personagem na lista.",
        "Defina o nome, a base, o esqueleto, as dimensões e a aparência do personagem.",
        "Edite as malhas originais ou os modelos convertidos. Escolha luta, entrada ou ambos; navegue pelos quatro trajes.",
        "Configure a entrada, a música, o vídeo e o moveset. Os controles originais de entrada e mídia continuam disponíveis.",
        "Confira o modelo, o orçamento de memória, as texturas e o relatório da conversão.",
        "Converta, salve uma nova cópia, compartilhe ou instale. O rodapé mantém as ações originais acessíveis."];
    public static void Log(string s)
    {
        try { var d=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PortIT");Directory.CreateDirectory(d);File.AppendAllText(Path.Combine(d,"forge-workspace.log"),DateTime.Now.ToString("s")+" "+s+Environment.NewLine); }catch{}
    }
    Workspace(Window window){w=window;}
    public static Workspace Install(Window window)
    {
        var x=new Workspace(window);
        try{x.Preflight();x.Build();x.Refresh();Log("V20 chronological workspace active; original editor controls retained.");return x;}
        catch{x.Restore();throw;}
    }
    static object? Read(object o,string name)
    {
        const BindingFlags f=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        return o.GetType().GetField(name,f)?.GetValue(o)??o.GetType().GetProperty(name,f)?.GetValue(o);
    }
    T F<T>(string n) where T:Control
    {
        if(fields.TryGetValue(n,out var c))return (T)c;
        var value=Read(w,n) as T??throw new InvalidOperationException("Original control missing: "+n);
        fields[n]=value;return value;
    }
    static Control Parent(Control c)=>c.GetLogicalParent() as Control??throw new InvalidOperationException("Parent missing: "+c.Name);
    static IEnumerable<Control> Parents(Control c)
    {for(var p=c.GetLogicalParent();p!=null;p=p.GetLogicalParent())if(p is Control a)yield return a;}
    static T Anc<T>(Control c,Func<T,bool>? predicate=null) where T:Control => Parents(c).OfType<T>().FirstOrDefault(x=>predicate==null||predicate(x))??throw new InvalidOperationException("Expected ancestor of "+c.Name+": "+typeof(T).Name);
    static Control Under(Control c,Panel parent)=>Parents(c).Prepend(c).FirstOrDefault(x=>ReferenceEquals(x.GetLogicalParent(),parent))??throw new InvalidOperationException("Expected direct branch for "+c.Name);
    static void Need(bool b,string s){if(!b)throw new InvalidOperationException(s);}
    static TextBlock Text(string text,double size=12,bool bold=false)=>new(){Text=text,FontSize=size,FontWeight=bold?FontWeight.SemiBold:FontWeight.Normal,TextWrapping=TextWrapping.Wrap};
    static Button B(string text,Action action)
    {
        var b=new Button{Content=text,Padding=new Thickness(10,6),Margin=new Thickness(2),HorizontalAlignment=HorizontalAlignment.Left};
        b.Click+=(_,_)=>action();return b;
    }
    static void Accent(Button b,bool on){if(on&&!b.Classes.Contains("accent"))b.Classes.Add("accent");else if(!on&&b.Classes.Contains("accent"))b.Classes.Remove("accent");}
    static void Row(Control c,int row){Grid.SetRow(c,row);}
    static void Cell(Control c,int row,int col){Grid.SetRow(c,row);Grid.SetColumn(c,col);}
    void Move(Control c,Panel to,int row=0,int col=0)
    {
        var from=Parent(c) as Panel??throw new InvalidOperationException("Cannot move "+c.Name);
        int index=from.Children.IndexOf(c),r=Grid.GetRow(c),k=Grid.GetColumn(c),rs=Grid.GetRowSpan(c),cs=Grid.GetColumnSpan(c);
        Need(index>=0,"Missing child");
        from.Children.RemoveAt(index);
        undo.Add(()=>{to.Children.Remove(c);Cell(c,r,k);Grid.SetRowSpan(c,rs);Grid.SetColumnSpan(c,cs);from.Children.Insert(Math.Min(index,from.Children.Count),c);});
        Cell(c,row,col);Grid.SetRowSpan(c,1);Grid.SetColumnSpan(c,1);to.Children.Add(c);
    }
    void Add(Panel p,Control c,int row=0,int col=0)
    {Cell(c,row,col);p.Children.Add(c);undo.Add(()=>p.Children.Remove(c));}
    void Rename(Expander exp,string label)
    {var old=exp.Header;undo.Add(()=>exp.Header=old);exp.Header=label;}
    void Preflight()
    {
        originalScroll=F<ScrollViewer>("PortWorkspaceScroll");
        workspace=F<Grid>("PortWorkspaceGrid");
        root=Parent(originalScroll) as Grid??throw new InvalidOperationException("Original root grid missing");
        Need(ReferenceEquals(w.Content,root)&&root.RowDefinitions.Count==3&&Grid.GetRow(originalScroll)==1,"Unexpected root rows");
        Need(workspace.ColumnDefinitions.Count==5,"Unexpected workspace columns");
        left=Under(F<ListBox>("WrestlerList"),workspace);
        center=Under(F<Image>("PreviewImage"),workspace) as Grid??throw new InvalidOperationException("Original central grid missing");
        right=Under(F<ComboBox>("StyleBox"),workspace);
        Need(Grid.GetColumn(left)==0&&Grid.GetColumn(center)==2&&Grid.GetColumn(right)==4,"Unexpected workspace position");
        splitLeft=workspace.Children.Single(c=>Grid.GetColumn(c)==1);
        splitRight=workspace.Children.Single(c=>Grid.GetColumn(c)==3);
        settings=Anc<StackPanel>(F<ComboBox>("StyleBox"),p=>p.Children.OfType<Expander>().Count()>=4);
        settingsScroll=Anc<ScrollViewer>(settings);
        primary=Anc<Expander>(F<ComboBox>("AttireBox"));
        project=Anc<Expander>(F<StackPanel>("AttireSlotsHost"));
        body=Anc<Expander>(F<ComboBox>("StyleBox"));
        identity=Anc<Expander>(F<TextBox>("ModIdBox"));
        appearance=Anc<Expander>(F<ComboBox>("SweatBox"));
        detail=Anc<Expander>(F<ComboBox>("BudgetBox"));
        Need(new[]{primary,project,body,identity,appearance,detail}.Distinct().Count()==6&&new[]{primary,project,body,identity,appearance,detail}.All(c=>settings.Children.Contains(c)),"Original groups have changed");
        actionHost=Anc<StackPanel>(F<Button>("PortButton"),p=>Parents(F<Button>("ReplaceButton")).Contains(p));
        Need(Parent(actionHost) is Grid && actionHost.Children.Count>=4,"Original action block missing");
        attireHost=F<StackPanel>("AttireSlotsHost");builtPicker=F<ComboBox>("BuiltAttirePicker");
        // Require the editor's original controls, including the advanced V20.6 actions.
        foreach(var n in new[]{"PrePort3DButton","View3DButton","RemoveMeshButton","SourcePreviewButton","MeshList","OutfitRing","OutfitEntrance","AddAttireSlotButton","OpenSvrmodButton","SaveSvrmodButton","CloseSvrmodButton","ImportedEditPanel","ImportedRenderMainBrowseButton","ImportedRenderFullBrowseButton","ImportedRenderSmallBrowseButton","RenderBrowseButton","ReportText","DiscordButton","InstallButton","AttireButton","ShareButton","OpenButton","PortAllButton","GameBrowse","BuiltLookPicker"})
            F<Control>(n);
    }
    void Build()
    {
        // Root: original header, new workflow navigator, original workspace, original
        // actions across the entire width, original status bar. No original button is recreated.
        var rows=root.RowDefinitions;var originalRootChildren=root.Children.ToArray();
        var oldPositions=originalRootChildren.ToDictionary(c=>c,c=>Grid.GetRow(c));
        undo.Add(()=>{root.RowDefinitions=rows;foreach(var p in oldPositions)Row(p.Key,p.Value);});
        root.RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto,Auto");
        foreach(var c in originalRootChildren)if(oldPositions[c]==1)Row(c,2);else if(oldPositions[c]==2)Row(c,4);
        var nav=new StackPanel{Spacing=4,Margin=new Thickness(12,5,12,5)};
        var bar=new WrapPanel{Orientation=Orientation.Horizontal};
        for(int i=0;i<Names.Length;i++){int n=i;var b=B((i+1).ToString("00")+"  "+Names[i],()=>Safe(()=>Navigate(n)));stepButtons.Add(b);bar.Children.Add(b);}
        focusButton=B("Ampliar edição",()=>Safe(()=>SetFocus(!focusMode)));bar.Children.Add(focusButton);
        nav.Children.Add(bar);
        var info=new Grid{ColumnDefinitions=new ColumnDefinitions("*,12,*")};
        stepHint=Text(Hints[0],11);stepHint.Opacity=.83;
        summary=Text("",11,true);summary.HorizontalAlignment=HorizontalAlignment.Right;
        info.Children.Add(stepHint);Grid.SetColumn(summary,2);info.Children.Add(summary);nav.Children.Add(info);
        Add(root,new Border{Classes={"panel"},Padding=new Thickness(4),Child=nav},1);

        leftWidth=workspace.ColumnDefinitions[0].Width;rightWidth=workspace.ColumnDefinitions[4].Width;
        var oldWidths=workspace.ColumnDefinitions.Select(c=>c.Width).ToArray();
        undo.Add(()=>{for(int i=0;i<5;i++)workspace.ColumnDefinitions[i].Width=oldWidths[i];});
        workspace.ColumnDefinitions[0].Width=new GridLength(248);
        workspace.ColumnDefinitions[1].Width=new GridLength(6);
        workspace.ColumnDefinitions[2].Width=new GridLength(1,GridUnitType.Star);
        workspace.ColumnDefinitions[3].Width=new GridLength(6);
        workspace.ColumnDefinitions[4].Width=new GridLength(330);
        leftWidth=workspace.ColumnDefinitions[0].Width;rightWidth=workspace.ColumnDefinitions[4].Width;
        // Move entire original configuration groups, not their descendants.
        var centerHolder=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};
        Add(workspace,centerHolder,0,2);
        var modelPage=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};
        Move(primary,modelPage,0);
        Rename(primary,"Attire 1 · Modelos de luta e entrada");
        Move(center,modelPage,1);
        var cr=center.RowDefinitions;
        if(cr.Count==3)
        {
            var heights=cr.Select(r=>r.Height).ToArray();
            undo.Add(()=>{for(int i=0;i<3;i++)cr[i].Height=heights[i];});
            cr[0].Height=new GridLength(3,GridUnitType.Star);cr[1].Height=new GridLength(6);cr[2].Height=new GridLength(2,GridUnitType.Star);
        }
        SeparatePreview();
        var projectPage=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};
        var slotBar=new WrapPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(5,5,5,0)};
        for(int i=0;i<4;i++){int n=i+1;slots[i]=B("Attire "+n,()=>Safe(()=>GoSlot(n)));slotBar.Children.Add(slots[i]);}
        addShortcut=B("+ Adicionar traje",()=>Safe(()=>{
            workTabs.SelectedIndex=1;
            project.IsExpanded=true;
            var original=F<Button>("AddAttireSlotButton");
            if(original.IsEnabled)original.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }));
        slotBar.Children.Add(addShortcut);centerHolder.Children.Add(slotBar);
        slotHint=Text("Cada traje mantém suas próprias malhas e prévias de luta e entrada.",11);slotHint.Margin=new Thickness(8,3,8,6);projectPage.Children.Add(slotHint);
        var projectContent=new StackPanel{Spacing=4,Margin=new Thickness(5)};
        Move(project,projectContent);
        Rename(project,"Projeto SVRMOD · Attires, renders e configurações individuais");
        bool expanded=project.IsExpanded;undo.Add(()=>project.IsExpanded=expanded);project.IsExpanded=true;
        projectScroll=new ScrollViewer{Content=projectContent,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
        Row(projectScroll,1);projectPage.Children.Add(projectScroll);
        workTabs=new TabControl{ItemsSource=new[]{new TabItem{Header="Modelo / edição 3D",Content=modelPage},new TabItem{Header="Trajes 1–4 / projeto",Content=projectPage}},SelectedIndex=0};
        Row(workTabs,1);centerHolder.Children.Add(workTabs);
        // Restore a useful chronological order on the right; all groups stay in their original parent.
        var oldOrder=settings.Children.ToArray();
        undo.Add(()=>{settings.Children.Clear();foreach(var c in oldOrder)settings.Children.Add(c);});
        foreach(var c in new[]{identity,body,appearance,detail})settings.Children.Remove(c);
        int at=Math.Min(1,settings.Children.Count);
        foreach(var c in new[]{identity,body,appearance,detail})settings.Children.Insert(at++,c);
        Rename(identity,"Identidade · Nome, ID e destino");
        Rename(body,"Esqueleto e dimensões");
        Rename(appearance,"Aparência · Cabelo, pele, rosto e moveset");
        Rename(detail,"Qualidade · Memória e texturas");
        // Put native export controls in a responsive wrap panel. Keep the original group
        // grids, original Click handlers, enabled states and bindings.
        Move(actionHost,root,3);
        var actionChildren=actionHost.Children.ToArray();
        var wrap=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Stretch};
        actionHost.Children.Add(wrap);undo.Add(()=>actionHost.Children.Remove(wrap));
        foreach(var c in actionChildren)
        {
            if(c is Border)continue;
            var margin=c.Margin;undo.Add(()=>c.Margin=margin);c.Margin=new Thickness(3,2);
            Move(c,wrap);
        }
        var oldMargin=actionHost.Margin;undo.Add(()=>actionHost.Margin=oldMargin);actionHost.Margin=new Thickness(12,3,12,4);
        // Event subscriptions only observe the real selection and conversion state.
        workTabs.SelectionChanged+=OnTab;
        F<ListBox>("WrestlerList").SelectionChanged+=OnWrestler;
        F<Button>("OpenSvrmodButton").Click+=OnImport;
        F<Button>("AddAttireSlotButton").Click+=OnAdd;
        builtPicker.SelectionChanged+=OnBuilt;
        w.Closed+=OnClosed;
        timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(350)};
        timer.Tick+=(_,_)=>Safe(Refresh);timer.Start();
    }
    void SeparatePreview()
    {
        // Separate the original overlay toolbar from the image, if its actual compiled
        // hierarchy matches. No changes to the independent 3D viewer window.
        var image=F<Image>("PreviewImage");
        if(Parent(image) is not Grid g || Parent(g) is not Border border)return;
        var title=Under(F<TextBlock>("PreviewTitle"),g);
        var outfits=Under(F<Control>("OutfitBar"),g);
        var tools=Under(F<Button>("View3DButton"),g);
        var built=Under(F<Control>("BuiltAttireViewerPanel"),g);
        if(new[]{title,outfits,tools,built}.Distinct().Count()!=4||!Parents(F<Button>("CopyPicButton")).Contains(tools)||!Parents(F<Button>("SavePicButton")).Contains(tools))return;
        var layout=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto")};
        var header=new WrapPanel{Orientation=Orientation.Horizontal};
        var footer=new WrapPanel{Orientation=Orientation.Horizontal};
        var oldChild=border.Child;
        border.Child=null;layout.Children.Add(g);Row(g,1);border.Child=layout;
        undo.Add(()=>{border.Child=null;layout.Children.Remove(g);Row(g,0);border.Child=oldChild;});
        foreach(var c in new[]{title,outfits,tools,built})
        {
            var m=c.Margin;var h=c.HorizontalAlignment;var v=c.VerticalAlignment;
            undo.Add(()=>{c.Margin=m;c.HorizontalAlignment=h;c.VerticalAlignment=v;});
            c.Margin=new Thickness(5,3);c.HorizontalAlignment=HorizontalAlignment.Left;c.VerticalAlignment=VerticalAlignment.Center;
        }
        Move(title,header);Move(outfits,header);Move(built,layout,2);Move(tools,footer);
        layout.Children.Add(header);Row(footer,3);layout.Children.Add(footer);
    }
    void OnClosed(object? s,EventArgs e){disposed=true;timer?.Stop();}
    void OnTab(object? s,SelectionChangedEventArgs e)
    {
        if(!ReferenceEquals(e.Source,workTabs))return;
        if(workTabs.SelectedIndex==1){stage=2;Refresh();}else if(workTabs.SelectedIndex==0){int n=Number(builtPicker.SelectedItem);selectedSlot=n>=1&&n<=4?n:1;Refresh();}
    }
    void OnWrestler(object? s,SelectionChangedEventArgs e)
    {
        Dispatcher.UIThread.Post(()=>Safe(()=>{if(stage==0&&F<ListBox>("WrestlerList").SelectedItem!=null){stage=1;Refresh();}}),DispatcherPriority.Background);
    }
    void OnImport(object? s,RoutedEventArgs e){stage=0;Refresh();}
    void OnAdd(object? s,RoutedEventArgs e)
    {
        Dispatcher.UIThread.Post(()=>Safe(()=>{Refresh();if(liveSlots.Count>0)GoSlot(liveSlots.Keys.Max());}),DispatcherPriority.Background);
    }
    void OnBuilt(object? s,SelectionChangedEventArgs e){if(Number(builtPicker.SelectedItem) is int n&&n>=1&&n<=4){selectedSlot=n;Safe(Refresh);}}
    static int Number(object? o)
    {
        if(o is int i)return i;
        if(o==null)return 0;
        foreach(string key in new[]{"Number","Slot","Index","Attire"})if(Read(o,key) is int n&&n>=1&&n<=4)return n;
        var s=o.ToString()??"";
        var m=System.Text.RegularExpressions.Regex.Match(s,@"(?:Attire|Traje)\s*([1-4])",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success?int.Parse(m.Groups[1].Value):0;
    }
    void Refresh()
    {
        if(disposed)return;
        liveSlots.Clear();builtSlots.Clear();
        if(Read(w,"additionalAttires") is IEnumerable items)
            foreach(var x in items)if(x!=null&&Number(x) is int n&&n>=2&&n<=4&&Read(x,"Container") is Control card&&attireHost.Children.Contains(card))
            {
                liveSlots[n]=(x,card);
                // Larger views in the wide central page. No hidden controls or
                // reparenting inside the dynamically generated attire cards.
                if(resizedSlots.Add(card))
                {
                    foreach(string k in new[]{"RingImage","EntranceImage"})if(Read(x,k) is Image im)
                    {var width=im.Width;var height=im.Height;undo.Add(()=>{im.Width=width;im.Height=height;});im.Width=190;im.Height=230;}
                }
            }
        foreach(var item in builtPicker.Items)if(item!=null&&Number(item) is int n&&n>=1&&n<=4)builtSlots[n]=item;
        if(selectedSlot>1&&!liveSlots.ContainsKey(selectedSlot)&&!builtSlots.ContainsKey(selectedSlot))selectedSlot=1;
        for(int i=0;i<4;i++)
        {
            int n=i+1;bool available=n==1||liveSlots.ContainsKey(n)||builtSlots.ContainsKey(n);
            var label="Attire "+n+(available?"":" · vazio");if(!Equals(slots[i].Content,label))slots[i].Content=label;if(slots[i].IsEnabled!=available)slots[i].IsEnabled=available;Accent(slots[i],n==selectedSlot);
        }
        addShortcut.IsEnabled=F<Button>("AddAttireSlotButton").IsEnabled;
        for(int i=0;i<stepButtons.Count;i++)Accent(stepButtons[i],i==stage);
        var imported=F<Control>("ImportedEditPanel").IsVisible;
        var id=F<TextBox>(imported?"ImportedModIdBox":"ModIdBox").Text??"";
        var name=F<TextBox>(imported?"ImportedModNameBox":"ModNameBox").Text??"";
        bool busy=F<Control>("Busy").IsVisible;
        int count=new HashSet<int>(liveSlots.Keys.Concat(builtSlots.Keys).Append(1)).Count;
        string state=busy?"Processando":F<Button>("InstallButton").IsEnabled?"Conversão disponível":imported?"Projeto importado":F<ListBox>("WrestlerList").SelectedItem!=null?"Modelo selecionado":"Sem modelo";
        var status=state+"  ·  "+(name.Length==0?id:name)+"  ·  "+count+"/4 trajes";
        if(last!=status){summary.Text=status;last=status;}
        stepHint.Text=Hints[stage];
        slotHint.Text="Attire "+selectedSlot+" · "+count+"/4 ocupados · Luta, entrada, malhas e render preservados.";
    }
    void GoSlot(int n)
    {
        selectedSlot=n;stage=2;
        if(n==1){workTabs.SelectedIndex=0;if(builtSlots.TryGetValue(1,out var first))builtPicker.SelectedItem=first;selectedSlot=1;}
        else if(liveSlots.TryGetValue(n,out var x))
        {
            workTabs.SelectedIndex=1;project.IsExpanded=true;
            Dispatcher.UIThread.Post(()=>x.Card.BringIntoView(),DispatcherPriority.Loaded);
        }
        else if(builtSlots.TryGetValue(n,out var item))
        {
            workTabs.SelectedIndex=0;
            builtPicker.SelectedItem=item;
        }
        Refresh();
    }
    void Navigate(int n)
    {
        stage=n;
        if(focusMode&&(n==0||n==1||n==4||n==5))SetFocus(false);
        switch(n)
        {
            case 0: F<TextBox>("SourceBox").Focus();break;
            case 1: identity.IsExpanded=true;body.IsExpanded=true;identity.BringIntoView();break;
            case 2: workTabs.SelectedIndex=0;primary.IsExpanded=true;break;
            case 3: workTabs.SelectedIndex=0;primary.IsExpanded=true;stage=3;var media=F<Button>("DiscordButton");if(media.Content?.ToString()?.StartsWith("Discord",StringComparison.OrdinalIgnoreCase)!=true&&media.IsEnabled)media.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));else stepHint.Text="Painel de mídia indisponível. Verifique forge-media.log.";break;
            case 4:
                detail.IsExpanded=true;detail.BringIntoView();workTabs.SelectedIndex=0;
                var report=F<TextBlock>("ReportText");
                if(Parents(report).OfType<TabItem>().FirstOrDefault() is TabItem tab&&Parents(tab).OfType<TabControl>().FirstOrDefault() is TabControl tc)tc.SelectedItem=tab;
                break;
            case 5:
                if(F<Control>("ImportedEditPanel").IsVisible){workTabs.SelectedIndex=1;project.IsExpanded=true;Dispatcher.UIThread.Post(()=>F<Button>("SaveSvrmodButton").BringIntoView(),DispatcherPriority.Loaded);}
                else F<Button>("PortButton").Focus();
                break;
        }
        stage=n;Refresh();
    }
    void SetFocus(bool value)
    {
        if(focusMode==value)return;
        focusMode=value;
        if(value){leftWidth=workspace.ColumnDefinitions[0].Width;rightWidth=workspace.ColumnDefinitions[4].Width;}
        foreach(var c in new[]{left,right,splitLeft,splitRight})c.IsVisible=!value;
        workspace.ColumnDefinitions[0].Width=value?new GridLength(0):leftWidth;
        workspace.ColumnDefinitions[1].Width=new GridLength(value?0:6);
        workspace.ColumnDefinitions[3].Width=new GridLength(value?0:6);
        workspace.ColumnDefinitions[4].Width=value?new GridLength(0):rightWidth;
        focusButton.Content=value?"Mostrar laterais":"Ampliar edição";
        Accent(focusButton,value);
    }
    void Safe(Action action)
    {
        if(disposed)return;
        try{action();}catch(Exception ex){Log("Workspace action: "+ex);Restore();}
    }
    public void Restore()
    {
        if(disposed)return;
        disposed=true;timer?.Stop();
        if(focusMode)try{SetFocus(false);}catch{}
        if(workTabs!=null)workTabs.SelectionChanged-=OnTab;
        if(fields.TryGetValue("WrestlerList",out var list)&&list is ListBox lb)lb.SelectionChanged-=OnWrestler;
        if(fields.TryGetValue("OpenSvrmodButton",out var imp)&&imp is Button ib)ib.Click-=OnImport;
        if(fields.TryGetValue("AddAttireSlotButton",out var add)&&add is Button ab)ab.Click-=OnAdd;
        if(builtPicker!=null)builtPicker.SelectionChanged-=OnBuilt;
        w.Closed-=OnClosed;
        foreach(var a in undo.AsEnumerable().Reverse())try{a();}catch(Exception ex){Log("Restore: "+ex);}
        undo.Clear();
    }
}
