// Compatibility overlay for the user's customized V18.3 assemblies.
// Original controls, event handlers, view models and conversion engine are retained.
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
    static readonly ConditionalWeakTable<Window, object> Seen = new();
    public static void Initialize()
    {
        try { Register(); } catch(Exception e) { Log("Startup hook: " + e); }
    }
    static void Register()
    {
        Control.LoadedEvent.AddClassHandler<Control>((c,e) =>
        {
            var w = c as Window ?? TopLevel.GetTopLevel(c) as Window;
            if (w == null || w.GetType().FullName != "PortIT.MainWindow" || Seen.TryGetValue(w,out _)) return;
            Seen.Add(w,new object());
            Dispatcher.UIThread.Post(() =>
            {
                try { new AttireLayout(w).Install(); }
                catch(Exception ex) { Log("Layout not applied: " + ex); }
            },DispatcherPriority.Background);
        });
    }
    internal static void Log(string text)
    {
        try { File.AppendAllText(Path.Combine(AppContext.BaseDirectory,"Forge-layout.log"), DateTime.Now.ToString("s")+" "+text+Environment.NewLine); } catch {}
    }
}

internal sealed class AttireLayout
{
    readonly Window w;
    readonly bool pt = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="pt";
    readonly List<Action> undo = new();
    readonly Button[] buttons = new Button[4];
    readonly HashSet<Control> arranged = new();
    readonly Dictionary<int,(object Slot,Control Container)> slots = new();
    Grid original=null!, root=null!;
    StackPanel host=null!, mainConfig=null!;
    ComboBox built=null!;
    Button add=null!;
    TextBox name=null!;
    ScrollViewer extra=null!;
    Expander configExpander=null!;
    DispatcherTimer? timer;
    int active=1;
    bool changing, disposed;
    string signature="";
    string T(string a,string b)=>pt?a:b;
    public AttireLayout(Window window) { w=window; }
    static object? Read(object o,string field)
    {
        const BindingFlags f=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        return o.GetType().GetField(field,f)?.GetValue(o) ?? o.GetType().GetProperty(field,f)?.GetValue(o);
    }
    C Field<C>(string n) where C:class => Read(w,n) as C ?? throw new InvalidOperationException("Missing "+n);
    static Control Parent(Control c)=>c.GetLogicalParent() as Control ?? throw new InvalidOperationException("No logical parent: "+c.Name);
    static Panel PanelParent(Control c)=>Parent(c) as Panel ?? throw new InvalidOperationException("Parent is not panel: "+c.Name);
    static IEnumerable<Control> Ancestors(Control c)
    {
        for(var p=c.GetLogicalParent();p!=null;p=p.GetLogicalParent()) if(p is Control k) yield return k;
    }
    static int Number(object? o) => o is int i ? i : o!=null && Read(o,"Number") is int n ? n : 0;
    static void Cell(Control c,int row,int col=0){Grid.SetRow(c,row);Grid.SetColumn(c,col);Grid.SetRowSpan(c,1);Grid.SetColumnSpan(c,1);}
    void Move(Control c,Panel to,int row=0,int col=0)
    {
        var from=PanelParent(c); int idx=from.Children.IndexOf(c);
        int r=Grid.GetRow(c),k=Grid.GetColumn(c),rs=Grid.GetRowSpan(c),cs=Grid.GetColumnSpan(c);
        if(idx<0) throw new InvalidOperationException("Child missing");
        from.Children.RemoveAt(idx);
        undo.Add(()=>{to.Children.Remove(c); Grid.SetRow(c,r);Grid.SetColumn(c,k);Grid.SetRowSpan(c,rs);Grid.SetColumnSpan(c,cs);from.Children.Insert(Math.Min(idx,from.Children.Count),c);});
        Cell(c,row,col);to.Children.Add(c);
    }
    void Rollback()
    {
        disposed=true;timer?.Stop();
        if(original!=null)original.IsVisible=true;
        if(host!=null)foreach(var control in host.Children)control.IsVisible=true;
        foreach(var action in undo.AsEnumerable().Reverse()) try{action();}catch(Exception ex){StartupHook.Log("Rollback: "+ex.Message);}
    }
    public void Install()
    {
        try
        {
            var preview=Field<Image>("PreviewImage");
            var mesh=Field<Control>("MeshList");
            host=Field<StackPanel>("AttireSlotsHost");
            add=Field<Button>("AddAttireSlotButton");
            name=Field<TextBox>("Attire1NameBox");
            built=Field<ComboBox>("BuiltAttirePicker");
            var ring=Field<ComboBox>("AttireBox");var entrance=Field<ComboBox>("EntranceBox");
            var render=Field<Control>("RenderPathBox");var renderPreview=Field<Control>("RenderPreviewImage");
            var meshParents=Ancestors(mesh).ToHashSet();
            original=Ancestors(preview).OfType<Grid>().FirstOrDefault(g=>meshParents.Contains(g)&&Grid.GetColumn(g)==2&&g.GetLogicalParent() is Grid)
                ?? throw new InvalidOperationException("Central workspace not found");
            var workspace=PanelParent(original);
            var settings=PanelParent(host);
            if(!ReferenceEquals(PanelParent(add),settings)||!ReferenceEquals(PanelParent(name),settings)) throw new InvalidOperationException("Attire group changed");
            var ringGroup=Parent(ring);var entranceGroup=Parent(entrance);
            var renderGroup=Parent(render);
            // Verify the original controls are all movable before altering anything.
            _=PanelParent(ringGroup);_=PanelParent(entranceGroup);_=PanelParent(renderGroup);_=PanelParent(renderPreview);
            root=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto")};
            int index=workspace.Children.IndexOf(original), row=Grid.GetRow(original), col=Grid.GetColumn(original);
            int rowSpan=Grid.GetRowSpan(original), colSpan=Grid.GetColumnSpan(original);
            Cell(root,row,col);Grid.SetRowSpan(root,rowSpan);Grid.SetColumnSpan(root,colSpan);
            workspace.Children.Insert(index,root);
            undo.Add(()=>workspace.Children.Remove(root));
            Move(original,root,2);
            var nav=new WrapPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,4)};
            for(int n=1;n<=4;n++)
            {
                int number=n;
                var b=new Button{Content="Attire "+n,Margin=new Thickness(2),Padding=new Thickness(9,5),MinWidth=64};
                b.Click+=(_,_)=>Safe(()=>Select(number));
                buttons[n-1]=b;nav.Children.Add(b);
            }
            var oldText=add.Content;var oldTip=ToolTip.GetTip(add);
            undo.Add(()=>{add.Content=oldText;ToolTip.SetTip(add,oldTip);});
            add.Content=T("+ Adicionar","+ Add");ToolTip.SetTip(add,oldText);
            Move(add,nav);
            root.Children.Add(nav);
            mainConfig=new StackPanel{Spacing=4,Margin=new Thickness(2,0,2,4)};
            var configGrid=new Grid{ColumnDefinitions=new ColumnDefinitions("*,6,*")};
            Move(ringGroup,configGrid,0,0);Move(entranceGroup,configGrid,0,2);
            mainConfig.Children.Add(configGrid);Move(name,mainConfig);
            configExpander=new Expander{Header=T("Configurações do Attire 1","Attire 1 settings"),Content=mainConfig,IsExpanded=false,HorizontalAlignment=HorizontalAlignment.Stretch};
            Cell(configExpander,1);root.Children.Add(configExpander);
            extra=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,IsVisible=false};
            var holder=new Grid();
            extra.Content=holder;Move(host,holder);
            Cell(extra,2);root.Children.Add(extra);
            var renderStack=new StackPanel{Spacing=5};
            Move(renderGroup,renderStack);Move(renderPreview,renderStack);
            var renderExpander=new Expander{Header=T("Render do personagem","Character render"),Content=renderStack,IsExpanded=false,HorizontalAlignment=HorizontalAlignment.Stretch};
            Cell(renderExpander,3);root.Children.Add(renderExpander);
            // The old headings describe the controls that have moved. Hide headings only,
            // retain original text as tooltip; no functional controls are removed.
            foreach(var t in settings.Children.OfType<TextBlock>().ToArray())
            {
                string text=t.Text??"";
                if(text.Contains("ATTIRE 1-4",StringComparison.OrdinalIgnoreCase)||text.Contains("Attire 1.",StringComparison.OrdinalIgnoreCase)||text.Contains("Render personalizado do personagem",StringComparison.OrdinalIgnoreCase)||text.Contains("Character custom render",StringComparison.OrdinalIgnoreCase))
                {
                    bool old=t.IsVisible;undo.Add(()=>t.IsVisible=old);t.IsVisible=false;
                }
            }
            add.Click+=OnAdd;
            built.SelectionChanged+=OnBuilt;
            w.Closed+=OnClosed;
            timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
            timer.Tick+=(_,_)=>Safe(Sync);
            Sync();timer.Start();
            StartupHook.Log("Layout installed; original engine and controls retained.");
        }
        catch { Rollback(); throw; }
    }
    void OnAdd(object? sender,RoutedEventArgs e)
    {
        var before=slots.Keys.ToHashSet();
        Dispatcher.UIThread.Post(()=>Safe(()=>{Sync();var n=slots.Keys.Where(n=>!before.Contains(n)).OrderBy(n=>n).FirstOrDefault();if(n!=0)Select(n);}),DispatcherPriority.Background);
    }
    void OnBuilt(object? sender,SelectionChangedEventArgs e)
    {
        if(changing||disposed||extra.IsVisible)return;
        int n=Number(built.SelectedItem);
        if(n>=1&&n<=4){active=n;UpdateButtons();}
    }
    void OnClosed(object? sender,EventArgs e){disposed=true;timer?.Stop();}
    void Safe(Action action)
    {
        if(disposed)return;
        try{action();}catch(Exception ex){StartupHook.Log("Layout runtime fallback: "+ex);Rollback();}
    }
    Dictionary<int,object> BuiltItems()
    {
        var result=new Dictionary<int,object>();
        foreach(var item in built.Items)
        {int n=Number(item);if(item!=null&&n>=1&&n<=4)result[n]=item;}
        return result;
    }
    void Sync()
    {
        var fresh=new Dictionary<int,(object,Control)>();
        if(Read(w,"additionalAttires") is IEnumerable entries)
            foreach(var s in entries)
                if(s!=null&&Read(s,"Container") is Control c&&host.Children.Contains(c))
                {int n=Number(s);if(n>=2&&n<=4)fresh[n]=(s,c);}
        var bi=BuiltItems();
        var sig=string.Join(",",fresh.OrderBy(k=>k.Key).Select(k=>k.Key+":"+RuntimeHelpers.GetHashCode(k.Value.Item2)))+"|"+string.Join(",",bi.Keys.Order())+"|"+Number(built.SelectedItem);
        if(sig!=signature)
        {
            signature=sig;
            slots.Clear();foreach(var x in fresh)slots[x.Key]=x.Value;
            foreach(var x in slots.Values) ArrangeSlot(x.Slot,x.Container);
            if(active>1&&!slots.ContainsKey(active)&&!bi.ContainsKey(active))active=1;
            ApplyView();
        }
        var h=Math.Clamp((root.Bounds.Height-80)*0.45,115,360);
        foreach(var (slot,_) in slots.Values)
            foreach(string f in new[]{"RingImage","EntranceImage"})
                if(Read(slot,f) is Image image&&Math.Abs(image.Height-h)>8)image.Height=h;
    }
    void ArrangeSlot(object slot,Control container)
    {
        if(!arranged.Add(container))return;
        if(container is not StackPanel panel || Read(slot,"RingImage") is not Image ri || Read(slot,"EntranceImage") is not Image ei)return;
        if(Parent(ri) is not StackPanel rp||Parent(ei) is not StackPanel ep||Parent(rp) is not StackPanel pair||!ReferenceEquals(Parent(ep),pair)||!ReferenceEquals(Parent(pair),panel))return;
        var grid=new Grid{ColumnDefinitions=new ColumnDefinitions("*,8,*")};
        int idx=panel.Children.IndexOf(pair);
        panel.Children.Insert(Math.Min(1,idx),grid);undo.Add(()=>panel.Children.Remove(grid));
        Move(rp,grid,0,0);Move(ep,grid,0,2);
        bool old=pair.IsVisible;undo.Add(()=>pair.IsVisible=old);pair.IsVisible=false;
        foreach(var i in new[]{ri,ei})
        {
            var width=i.Width;var height=i.Height;var alignment=i.HorizontalAlignment;
            undo.Add(()=>{i.Width=width;i.Height=height;i.HorizontalAlignment=alignment;});
            i.Width=double.NaN;i.Height=230;i.HorizontalAlignment=HorizontalAlignment.Stretch;
        }
        foreach(var child in panel.Children.OfType<StackPanel>().Where(p=>p.Orientation==Orientation.Horizontal).ToArray())
        {
            // Keep all original buttons, but avoid clipping by letting their row wrap.
            if(child.Children.Count==0||child.Children.Any(x=>x is not Button))continue;
            var wrap=new WrapPanel{Orientation=Orientation.Horizontal};
            int at=panel.Children.IndexOf(child);panel.Children.Insert(at,wrap);
            undo.Add(()=>panel.Children.Remove(wrap));
            foreach(var control in child.Children.ToArray())Move(control,wrap);
            bool visible=child.IsVisible;undo.Add(()=>child.IsVisible=visible);child.IsVisible=false;
        }
    }
    void Select(int n)
    {
        if(n!=1&&!slots.ContainsKey(n)&&!BuiltItems().ContainsKey(n))return;
        active=n;ApplyView();
    }
    void ApplyView()
    {
        bool edit=slots.ContainsKey(active);
        original.IsVisible=!edit;extra.IsVisible=edit;configExpander.IsVisible=active==1;
        foreach(var (n,value) in slots)value.Container.IsVisible=edit&&n==active;
        if(!edit)
        {
            var bi=BuiltItems();
            if(bi.TryGetValue(active,out var item)&&!ReferenceEquals(built.SelectedItem,item))
            {changing=true;try{built.SelectedItem=item;}finally{changing=false;}}
        }
        UpdateButtons();
    }
    void UpdateButtons()
    {
        var bi=BuiltItems();
        for(int i=0;i<4;i++)
        {
            int n=i+1;var b=buttons[i];
            bool exists=n==1||slots.ContainsKey(n)||bi.ContainsKey(n);
            b.IsEnabled=exists;b.Content="Attire "+n+(exists?"":" · "+T("vazio","empty"));
            b.Classes.Set("accent",n==active);
        }
    }
}
