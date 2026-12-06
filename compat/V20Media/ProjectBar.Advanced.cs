using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Forge.Media;
public sealed partial class ProjectBar
{
    async Task Advanced()
    {
        if(scope==null){status.Text="Selecione um personagem e preencha seu ID.";return;}
        var captured=scope;
        var win=new Window{Title="Entrada e mídia · "+scope.ModId,Width=620,Height=560,MinWidth=430,MinHeight=330,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var g=new Grid{RowDefinitions=new RowDefinitions("*,Auto"),Margin=new Thickness(14)};
        var p=new StackPanel{Spacing=8};
        TextBox Edit(string label,string value){p.Children.Add(Text(label,12,true));var b=new TextBox{Text=value};p.Children.Add(b);return b;}
        TextBox FileEdit(string label,string value,string[] ext)
        {
            p.Children.Add(Text(label,12,true));var b=new TextBox{Text=value,IsReadOnly=true};
            var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto,Auto")};row.Children.Add(b);
            var choose=new Button{Content="Selecionar"};choose.Click+=async (_,_)=>{try{var f=await win.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions{AllowMultiple=false,Title=label,FileTypeFilter=[new FilePickerFileType(label){Patterns=ext}]});if(f.Count>0)b.Text=f[0].TryGetLocalPath()??"";}catch(Exception ex){status.Text=ex.Message;}};
            var clear=new Button{Content="Limpar"};clear.Click+=(_,_)=>b.Text="";Grid.SetColumn(choose,1);Grid.SetColumn(clear,2);row.Children.Add(choose);row.Children.Add(clear);p.Children.Add(row);return b;
        }
        p.Children.Add(Text("Movimento de entrada",12,true));
        var search=new TextBox{Watermark="Buscar entrada por lutador ou ID"};
        var picker=new ComboBox{HorizontalAlignment=HorizontalAlignment.Stretch,MaxDropDownHeight=330,PlaceholderText="Carregando entradas do jogo..."};
        var hint=Text("Lendo as entradas instaladas...",11);
        var current=existing.TryGetValue("entrance",out var original)?original:"";
        var entrance=new TextBox{Text=draft.Entrance,Watermark=current.Length>0?"Atual no SVRMOD: "+current:"Vazio = manter entrada original"};
        var rowEntrance=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto")};
        rowEntrance.Children.Add(entrance);
        var reset=new Button{Content="Manter original",Margin=new Thickness(5,0,0,0)};Grid.SetColumn(reset,1);rowEntrance.Children.Add(reset);
        p.Children.Add(search);p.Children.Add(picker);p.Children.Add(hint);
        p.Children.Add(Text("ID manual (opcional)",11));p.Children.Add(rowEntrance);
        var all=new List<EntranceCatalog.Row>();
        bool syncing=false,closed=false;
        void Filter()
        {
            syncing=true;
            try
            {
                var items=EntranceCatalog.Filter(all,search.Text);
                items.Insert(0,new EntranceCatalog.Row(0,"Manter original"));
                picker.ItemsSource=items;
                var id=entrance.Text?.Trim()??"";
                picker.SelectedItem=id.Length==0?items[0]:int.TryParse(id,out int n)?items.FirstOrDefault(x=>x.Id==n&&x.Name!="Manter original"):null;
            }
            finally{syncing=false;}
        }
        search.TextChanged+=(_,_)=>Filter();
        picker.SelectionChanged+=(_,_)=>{
            if(syncing||picker.SelectedItem is not EntranceCatalog.Row selected)return;
            syncing=true;try{entrance.Text=selected.Name=="Manter original"?"":selected.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);}finally{syncing=false;}
        };
        entrance.TextChanged+=(_,_)=>{if(!syncing)Filter();};
        reset.Click+=(_,_)=>{entrance.Text="";search.Text="";Filter();};
        string game=Txt("GameBox").Trim('"');
        win.Closed+=(_,_)=>closed=true;
        win.Opened+=async (_,_)=>{
            try
            {
                if(string.IsNullOrWhiteSpace(game)){hint.Text="Selecione a pasta do jogo na tela principal. O ID manual continua disponível.";picker.PlaceholderText="Pasta do jogo não selecionada";return;}
                all=await Task.Run(()=>EntranceCatalog.Load(game));
                if(closed)return;
                picker.PlaceholderText=all.Count>0?"Selecione uma entrada":"Nenhuma entrada localizada";
                hint.Text=all.Count>0?$"{all.Count} entradas instaladas · jogo e pacotes de movimentos":"Nenhuma entrada encontrada em pac/evt. Confira a pasta do jogo ou use o ID manual.";
                Filter();
            }
            catch(Exception ex){if(!closed){hint.Text="Não foi possível ler as entradas. Use o ID manual.";StartupHook.Log("Entrance list: "+ex);}}
        };
        var music=Edit("Música nativa (ID 1–253, alternativa ao arquivo)",draft.Music);var titan=Edit("Titantron nativo (ID, alternativa ao vídeo)",draft.Titantron);
        var moves=FileEdit("Moveset",draft.Moves,["*.txt"]);var voice=FileEdit("Anunciador (áudio)",draft.Voice,Audio);var announcer=Edit("Anunciador (código)",draft.Announcer);var call=Edit("Apelido (ID 0–83)",draft.Call);
        var err=Text("",11);err.Foreground=Brushes.OrangeRed;p.Children.Add(err);
        g.Children.Add(new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var save=new Button{Content="Salvar configurações",HorizontalAlignment=HorizontalAlignment.Right,Classes={"accent"}};
        string S(TextBox b)=>b.Text?.Trim()??"";
        save.Click+=(_,_)=>{try{
            if(Current()?.Key!=captured.Key)throw new InvalidOperationException("O projeto mudou.");
            var next=draft with{Entrance=S(entrance),Music=S(music),Titantron=S(titan),Moves=S(moves),Voice=S(voice),Announcer=S(announcer).ToUpperInvariant(),Call=S(call)};
            if(next.Music.Length>0)next=next with{Song=""};if(next.Titantron.Length>0)next=next with{Movie=""};
            next.Choice(captured.ModId).Validate();
            if(next.Moves.Length>0)next=next with{Moves=store.Capture(captured.Key,next.Moves)};
            if(next.Voice.Length>0)next=next with{Voice=store.Capture(captured.Key,next.Voice)};
            Save(next);win.Close();
        }catch(Exception ex){err.Text=ex.Message;}};
        Grid.SetRow(save,1);g.Children.Add(save);win.Content=g;await win.ShowDialog(w);
    }
}