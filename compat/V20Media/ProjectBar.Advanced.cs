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
        var entrance=Edit("Movimento de entrada (ID)",draft.Entrance);var music=Edit("Música nativa (ID 1–253, alternativa ao arquivo)",draft.Music);var titan=Edit("Titantron nativo (ID, alternativa ao vídeo)",draft.Titantron);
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