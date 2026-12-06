using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.Themes.Fluent;
using System.Reflection;

class TestApp:Application { public override void Initialize()=>Styles.Add(new FluentTheme()); }
class Fixture:Window
{
    public Grid PortWorkspaceGrid=new(){ColumnDefinitions=new ColumnDefinitions("286,8,*,8,390")};
    public ScrollViewer PortWorkspaceScroll=new();
    public ListBox WrestlerList=new(){ItemsSource=new[]{"Laredo","Other"}};
    public Image PreviewImage=new();
    public TextBlock PreviewTitle=new(){Text="Preview"},ReportText=new(){Text="report"};
    public StackPanel OutfitBar=new(),BuiltAttireViewerPanel=new(),AttireSlotsHost=new();
    public ToggleButton OutfitRing=new(),OutfitEntrance=new();
    public ComboBox StyleBox=new(),AttireBox=new(),EntranceBox=new(),SweatBox=new(),BudgetBox=new(),BuiltAttirePicker=new(),BuiltLookPicker=new();
    public TextBox ModIdBox=new(){Text="laredo"},ModNameBox=new(){Text="Laredo"},ImportedModIdBox=new(){Text="import"},ImportedModNameBox=new(){Text="Imported"},SourceBox=new();
    public StackPanel ImportedEditPanel=new(){IsVisible=false};
    public ProgressBar Busy=new(){IsVisible=false};
    public ListBox MeshList=new();
    public Button PortButton=new(){Content="Converter"},ReplaceButton=new(){Content="Substituir"},PrePort3DButton=new(){Content="Editar 3D"},View3DButton=new(){Content="3D convertido"},RemoveMeshButton=new(){Content="Remover peça"},SourcePreviewButton=new(){Content="Atualizar"},AddAttireSlotButton=new(){Content="Adicionar"},OpenSvrmodButton=new(){Content="Abrir"},SaveSvrmodButton=new(){Content="Salvar"},CloseSvrmodButton=new(){Content="Fechar"},ImportedRenderMainBrowseButton=new(){Content="Foto principal"},ImportedRenderFullBrowseButton=new(){Content="Foto corpo"},ImportedRenderSmallBrowseButton=new(){Content="Foto busto"},RenderBrowseButton=new(){Content="Render"},DiscordButton=new(){Content="Entrada e mídia"},InstallButton=new(){Content="Instalar",IsEnabled=false},AttireButton=new(){Content="Instalar traje"},ShareButton=new(){Content="Compartilhar"},OpenButton=new(){Content="Pasta"},PortAllButton=new(){Content="Portar todos"},GameBrowse=new(){Content="Jogo"},CopyPicButton=new(){Content="Copiar"},SavePicButton=new(){Content="Salvar PNG"};
    public List<Slot> additionalAttires=[];
    public Grid Root=new(){RowDefinitions=new RowDefinitions("Auto,*,Auto")};
    public Grid OriginalCenter=new(){RowDefinitions=new RowDefinitions("*,8,230")};
    public StackPanel Settings=new();
    public int Native3D,NativeRemove,NativePort,NativeMedia,NativeAdd,NativeSlotRemove;
    public Fixture()
    {
        Width=1366;Height=768;
        var header=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Children={GameBrowse,DiscordButton}};Root.Children.Add(header);
        PortWorkspaceScroll.Content=PortWorkspaceGrid;Grid.SetRow(PortWorkspaceScroll,1);Root.Children.Add(PortWorkspaceScroll);
        var source=new StackPanel{Children={SourceBox,OpenSvrmodButton,WrestlerList}};PortWorkspaceGrid.Children.Add(source);
        var split1=new GridSplitter();Grid.SetColumn(split1,1);PortWorkspaceGrid.Children.Add(split1);
        var pic=new Grid{Children={PreviewImage,new StackPanel{Children={PreviewTitle}},OutfitBar,new StackPanel{Children={CopyPicButton,SavePicButton,View3DButton}},BuiltAttireViewerPanel}};
        OutfitBar.Children.Add(OutfitRing);OutfitBar.Children.Add(OutfitEntrance);
        BuiltAttireViewerPanel.Children.Add(BuiltAttirePicker);BuiltAttireViewerPanel.Children.Add(BuiltLookPicker);
        OriginalCenter.Children.Add(new Border{Child=pic});
        var tabs=new TabControl{ItemsSource=new[]{new TabItem{Header="Mesh",Content=new StackPanel{Children={RemoveMeshButton,PrePort3DButton,SourcePreviewButton,MeshList}}},new TabItem{Header="Report",Content=ReportText}},SelectedIndex=0};
        Grid.SetRow(tabs,2);OriginalCenter.Children.Add(tabs);Grid.SetColumn(OriginalCenter,2);PortWorkspaceGrid.Children.Add(OriginalCenter);
        var split2=new GridSplitter();Grid.SetColumn(split2,3);PortWorkspaceGrid.Children.Add(split2);
        Expander Group(string label,params Control[] children){var p=new StackPanel();foreach(var c in children)p.Children.Add(c);return new Expander{Header=label,Content=p,IsExpanded=true};}
        foreach(var c in new[]{ImportedModIdBox,ImportedModNameBox} )ImportedEditPanel.Children.Add(c);
        foreach(var c in new[]{ImportedRenderMainBrowseButton,ImportedRenderFullBrowseButton,ImportedRenderSmallBrowseButton,SaveSvrmodButton,CloseSvrmodButton})ImportedEditPanel.Children.Add(c);
        Settings.Children.Add(new TextBlock{Text="chosen"});
        Settings.Children.Add(Group("Attire",AttireBox,EntranceBox));Settings.Children.Add(Group("Project",ImportedEditPanel,AttireSlotsHost,AddAttireSlotButton,RenderBrowseButton));
        Settings.Children.Add(Group("Body",StyleBox));Settings.Children.Add(Group("Identity",ModIdBox,ModNameBox));Settings.Children.Add(Group("Appearance",SweatBox));Settings.Children.Add(Group("Detail",BudgetBox));
        var right=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto")};
        var sv=new ScrollViewer{Content=Settings};Grid.SetRow(sv,1);right.Children.Add(sv);
        var actions=new StackPanel{Children={new Border(),PortButton,new Grid{Children={PortAllButton,ShareButton}},new Grid{Children={OpenButton,InstallButton}},new Grid{Children={AttireButton,ReplaceButton}}}};Grid.SetRow(actions,2);right.Children.Add(actions);
        Grid.SetColumn(right,4);PortWorkspaceGrid.Children.Add(right);Grid.SetRow(Busy,2);Root.Children.Add(Busy);Content=Root;
        PrePort3DButton.Click+=(_,_)=>Native3D++;
        RemoveMeshButton.Click+=(_,_)=>NativeRemove++;
        PortButton.Click+=(_,_)=>NativePort++;
        DiscordButton.Click+=(_,_)=>NativeMedia++;
        AddAttireSlotButton.Click+=(_,_)=>{
            NativeAdd++;
            var slot=new Slot(additionalAttires.Count+2);slot.Remove.Click+=(_,_)=>NativeSlotRemove++;additionalAttires.Add(slot);AttireSlotsHost.Children.Add(slot.Container);
        };
        BuiltAttirePicker.ItemsSource=new[]{new Built(1),new Built(3)};
    }
    public record Built(int Number);
    public sealed class Slot
    {
        public int Number;public StackPanel Container=new();public Image RingImage=new(){Width=110,Height=120},EntranceImage=new(){Width=110,Height=120};public Button Remove=new(){Content="Remover Luta/Entrada/Ambos"};
        public Slot(int n){Number=n;Container.Children.Add(RingImage);Container.Children.Add(EntranceImage);Container.Children.Add(Remove);}
    }
}
class Program
{
    static int count;
    static void Check(bool pass,string name){if(!pass)throw new Exception(name);Console.WriteLine("PASS "+name);count++;}
    static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    static T Get<T>(Workspace w,string n)=> (T)typeof(Workspace).GetField(n,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(w)!;
    static void Call(Workspace w,string n,params object[] p)=>typeof(Workspace).GetMethod(n,BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(w,p);
    static bool HasParent(Control c,Control parent){for(var p=c.GetLogicalParent();p!=null;p=p.GetLogicalParent())if(ReferenceEquals(p,parent))return true;return false;}
    static void Main(string[] args)
    {
        AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions()).SetupWithoutStarting();
        if(args.Contains("--startup"))
        {
            var actual=new PortIT.MainWindow();actual.Show();Dispatcher.UIThread.RunJobs();
            Check(actual.Root.RowDefinitions.Count==5,"automatic runtimeconfig startup hook installed workspace");
            actual.Close();return;
        }
        var f=new Fixture();f.Show();Dispatcher.UIThread.RunJobs();
        var controls=f.GetType().GetFields().Where(x=>typeof(Control).IsAssignableFrom(x.FieldType)).ToDictionary(x=>x.Name,x=>(Control)x.GetValue(f)!);
        var w=Workspace.Install(f);Dispatcher.UIThread.RunJobs();
        Check(f.Root.RowDefinitions.Count==5,"workflow root installed");
        Check(controls.All(x=>ReferenceEquals(x.Value,f.GetType().GetField(x.Key)!.GetValue(f))),"all original field instances retained");
        Check(HasParent(f.PortButton,f.Root)&&!HasParent(f.PortButton,f.Settings),"native actions moved to root");
        Check(!HasParent(f.AttireSlotsHost,f.Settings)&&!HasParent(f.AttireBox,f.Settings),"entire original attire groups moved to center");
        Check(HasParent(f.PrePort3DButton,f.OriginalCenter)&&HasParent(f.RemoveMeshButton,f.OriginalCenter),"3D and scoped removal remain in original editor");
        Click(f.PrePort3DButton);Click(f.RemoveMeshButton);Click(f.PortButton);Check(f.Native3D==1&&f.NativeRemove==1&&f.NativePort==1,"original callbacks still invoked");
        Click(Get<List<Button>>(w,"stepButtons")[3]);Check(f.NativeMedia==1,"media navigation delegates to native command");
        Click(Get<Button>(w,"addShortcut"));Dispatcher.UIThread.RunJobs();Call(w,"Refresh");Check(f.NativeAdd==1&&f.additionalAttires.Count==1,"native add exactly once");
        var slot=f.additionalAttires[0];Check(f.AttireSlotsHost.Children.Contains(slot.Container)&&slot.RingImage.Width==190,"dynamic card preserved and preview enlarged");
        Click(slot.Remove);Check(f.NativeSlotRemove==1,"dynamic slot removal handler retained");
        Click(Get<Button[]>(w,"slots")[2]);Check(ReferenceEquals(f.BuiltAttirePicker.SelectedItem,f.BuiltAttirePicker.Items[1]),"built slot uses original picker");
        Click(Get<Button[]>(w,"slots")[0]);Check(ReferenceEquals(f.BuiltAttirePicker.SelectedItem,f.BuiltAttirePicker.Items[0]),"return to attire 1 synchronizes picker");
        Click(Get<Button>(w,"focusButton"));Check(f.PortWorkspaceGrid.ColumnDefinitions[0].Width.Value==0,"explicit focus mode");
        Click(Get<List<Button>>(w,"stepButtons")[0]);Check(f.PortWorkspaceGrid.ColumnDefinitions[0].Width.Value>0,"navigation restores sidebars");
        w.Restore();Dispatcher.UIThread.RunJobs();
        Check(f.Root.RowDefinitions.Count==3&&HasParent(f.AttireSlotsHost,f.Settings)&&HasParent(f.AttireBox,f.Settings),"rollback restores original groups");
        Check(f.OriginalCenter.GetLogicalParent()==f.PortWorkspaceGrid&&slot.RingImage.Width==110,"rollback restores preview and slot sizes");
        Check(controls.All(x=>ReferenceEquals(x.Value,f.GetType().GetField(x.Key)!.GetValue(f))),"rollback keeps references");
        f.Close();Console.WriteLine(count+" tests passed");
    }
}
namespace PortIT { class MainWindow:Fixture {} }
