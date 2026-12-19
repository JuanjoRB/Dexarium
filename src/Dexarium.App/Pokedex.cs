using Dexarium.Presentation;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Dexarium.Domain;
using Dexarium.Completion;
namespace Dexarium.App;

public sealed partial class Shell
{
    Control Dex()
    {
        var a=vm.Report!;
        var picker=new ComboBox {ItemsSource=vm.Saves.Select(s=>$"{s.Info.Trainer} · {s.Info.Display()} · {s.Info.Filename}").ToArray(),
            SelectedIndex=Array.IndexOf(vm.Saves,vm.Selected),Width=compact?248:320};
        AutomationProperties.SetName(picker,"Pokédex source save");
        picker.SelectionChanged+=(_,_)=>{
            if(picker.SelectedIndex>=0 && picker.SelectedIndex<vm.Saves.Length && vm.Saves[picker.SelectedIndex]!=vm.Selected)
                vm.Run(()=>vm.Select(vm.Saves[picker.SelectedIndex]));
        };
        var list=new ListBox { Background=Ink(P.Ground),BorderThickness=new Thickness(0),Padding=new Thickness(0) };
        AutomationProperties.SetName(list,"Game Pokédex");
        var inspector=new ContentControl {HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var collection=vm.CollectionDex(DexMode.National).Filter().ToDictionary(x=>x.Species.Number);
        string Status(DexEntry e)=>e.Owned?"Caught":e.Seen?"Seen":"Missing";
        void Show(DexEntry e)
        {
            inspector.Content=Scroll(SpeciesDetails(collection[e.Species],DexMode.National,false,e));
        }
        list.SelectionChanged+=(_,_)=>{if(list.SelectedItem is ListBoxItem {Tag:DexEntry e})Show(e);};
        void Refresh(string query)
        {
            var items=new List<ListBoxItem>();
            foreach(var e in a.Dex)
            {
                if(!($"{e.Species:D3} {e.Name} {Status(e)}").Contains(query.TrimStart('#'),StringComparison.OrdinalIgnoreCase))continue;
                var item=new ListBoxItem { Tag=e, Padding=new Thickness(0),HorizontalContentAlignment=HorizontalAlignment.Stretch,
                    Content=Columns("44,44,*,Auto",Caption(e.Species.ToString("D3")),SpriteImage(e.Species,e.Name,size:32),
                        Txt(e.Name,14,bold:true),Txt(Status(e),13,e.Owned?Silver:P.Soft)) };
                var cells=(Control)item.Content!;
                item.Content=null;
                var row = new Border { Padding = new Thickness(8,8,16,8),Child=cells, BorderThickness=new Thickness(3,0,0,0) };
                item.Template = new Avalonia.Controls.Templates.FuncControlTemplate<ListBoxItem>((_,_)=>row);
                void Highlight()
                {
                    row.Background=Ink(item.IsSelected?P.Selection:item.IsPointerOver?P.Surface:P.Ground);
                    row.BorderBrush=Ink(item.IsFocused?P.Focus:item.IsSelected?P.Accent:P.Ground);
                }
                item.PropertyChanged+=(_,change)=>{
                    if(change.Property==ListBoxItem.IsSelectedProperty || change.Property==IsPointerOverProperty || change.Property==IsFocusedProperty) Highlight();
                };
                Highlight();
                AutomationProperties.SetName(item,$"{e.Species} {e.Name}, {Status(e)}");
                items.Add(item);
            }
            list.ItemsSource=items;
            if(items.Count>0){list.SelectedIndex=0;list.ScrollIntoView(0);}
            else inspector.Content=Box(Txt("No species match your search."),16,P.Surface);
        }
        Refresh("");
        var searchBar=Search("Search name, number or status    ⌘F",Refresh);
        var header=Stack(Gap,Columns("*,Auto",DexPicker(),picker),
            Columns("*,16,*",DexMeter("Seen",a.Dex.Count(x=>x.Seen),a.Dex.Length,false,HelpTopic.Seen),
                new Border(),DexMeter("● Caught",a.Dex.Count(x=>x.Owned),a.Dex.Length,false,HelpTopic.Caught)),new Border());
        return Above(header,Columns("1.2*,16,*",Above(searchBar,list),new Border(),inspector));
    }
}
