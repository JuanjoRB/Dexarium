using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Dexarium.Domain;
using Dexarium.Application;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell
{
    readonly string bankDrag="dexarium-"+Guid.NewGuid();
    bool dragging;
    void DropHere(Control target,Guid box,Guid? slot=null)
    {
        DragDrop.SetAllowDrop(target,true);
        target.AddHandler(DragDrop.DragOverEvent,(_,e)=>{
            if(!dragging)return;
            e.DragEffects=DragDropEffects.Move;
            e.Handled=true;
        });
        target.AddHandler(DragDrop.DropEvent,(_,e)=>{
            if(!dragging || e.DataTransfer.TryGetText()!=bankDrag)return;
            e.Handled=true;
            e.DragEffects=DragDropEffects.Move;
            Avalonia.Threading.Dispatcher.UIThread.Post(()=>BankAction(()=>MoveSelection(box,slot)));
        });
    }

    void DragMember(Button button,Guid id,Action select)
    {
        Point? origin=null;
        button.AddHandler(PointerPressedEvent,(_,e)=>{
            origin=e.GetCurrentPoint(button).Properties.IsLeftButtonPressed?e.GetPosition(button):null;
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
        button.AddHandler(PointerReleasedEvent,(_,_)=>origin=null,Avalonia.Interactivity.RoutingStrategies.Tunnel);
        button.AddHandler(PointerMovedEvent,async (_,e)=>{
            if(dragging || origin is not Point start || !e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)return;
            var pos=e.GetPosition(button);
            if(Math.Abs(pos.X-start.X)+Math.Abs(pos.Y-start.Y)<8)return;
            origin=null;
            if(!Bank.Selected.Contains(id))select();
            var transfer=new DataTransfer();
            transfer.Add(DataTransferItem.CreateText(bankDrag));
            dragging=true;
            try { await DragDrop.DoDragDropAsync(e,transfer,DragDropEffects.Move); }
            catch(Exception error){vm.Run(()=>{},error.Message);}
            finally {dragging=false;}
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    Control BankPage()
    {
        if(!Bank.Enabled)return Stack(Gap,Stamp("Pokémon Bank",P.Accent),Txt("This archive uses version 1.",22,bold:true),
            Txt("Use the --migrate command to create a separate version 2 archive before opening Bank."));
        if(Bank.Box is not {} box)return Stack(Gap,new Landscape(140),Stamp("Pokémon Bank",P.Accent),
            Txt("Create your first storage box",24,bold:true),
            Txt("Choose New box above. Then select Pokémon from your saves or import .pk1, .pk3, .ek3, .pk4, .ek4, .pk5, .ek5, .pk6, .ek6, .pk7 or .ek7 files.",14,P.Soft));
        var entries=Bank.Entries();
        var occupied=entries.ToDictionary(e=>e.Slot.Id);
        var tabs=Row(Small);
        foreach(var b in Bank.Boxes)
        {
            var tab=Command(b.Name,()=>{Bank.Switch(b.Id);Go("Bank");},selected:b.Id==box.Id);
            DropHere(tab,b.Id);
            tabs.Children.Add(tab);
        }
        if(Bank.Removed().Length>0)tabs.Children.Add(Command("Restore…",()=>BankAction(RestoreMember)));
        var nav=new ScrollViewer {Content=tabs,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var grid=new Grid();
        var viewport=Scroll(grid);
        var inspector=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var label=Caption("");
        var controls=new List<Button>();
        var badges=new Dictionary<Guid,TextBlock>();
        Guid[] order=[];
        int columns=compact?3:5;
        void Details()
        {
            foreach(var (id,t) in badges)
            {
                t.Text=Bank.Selected.Contains(id)?"✓":"";
            }
            var active=entries.FirstOrDefault(x=>x.Id==Bank.Selected.LastOrDefault());
            inspector.Content=BankInspector(active);
            label.Text=Bank.Selected.Count+" selected";
        }
        void Fill()
        {
            grid.Children.Clear();grid.RowDefinitions.Clear();
            controls.Clear();badges.Clear();
            grid.ColumnDefinitions=new ColumnDefinitions(string.Join(",",Enumerable.Repeat("*",columns)));
            var cells=Bank.Filter.Active?Bank.Filter.Apply(entries).Select(e=>(e.Slot,Member:(BankEntry?)e)).ToArray():
                box.Slots.Select(s=>(Slot:s,Member:occupied.GetValueOrDefault(s.Id))).ToArray();
            order=cells.Where(x=>x.Member!=null).Select(x=>x.Member!.Id).ToArray();
            if(cells.Length==0){grid.Children.Add(Txt("No matches."));}
            for(int i=0;i<cells.Length;i++)
            {
                var (slot,entry)=cells[i];
                int index=i;
                if(index%columns==0)grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                var number=Caption(slot.Position.ToString("D2"));
                Button cell;
                if(entry==null)
                {
                    var cross=Txt("+",20,P.Soft);
                    cross.HorizontalAlignment=HorizontalAlignment.Center;
                    cell=Press(Stack(8,number,cross,Txt("Empty",12,P.Soft)),$"Empty slot {slot.Position}",()=>{
                        if(Bank.Selected.Count>0)BankAction(()=>MoveSelection(box.Id,slot.Id));
                        else BankAction(ImportSave);
                    },framed:true);
                    DropHere(cell,box.Id,slot.Id);
                }
                else
                {
                    var a=entry.A;
                    var selected=Txt("",16,P.Accent,true);
                    badges.Add(entry.Id,selected);
                    var legality=Bank.Legality(entry);
                    var marker=Txt(legality.Status.Label(),12,StatusColor(legality.Status),true);
                    ToolTip.SetTip(marker,legality.Status==LegalityStatus.Fishy
                        ?LegalityText.Note+"\n"+legality.Summary():legality.Summary());
                    var top=Columns("*,Auto,Auto",number,Txt(entry.Identity.Favorite?"★":"",14,P.Focus),selected);
                    var name=Txt(entry.Species,13,P.Text,true);
                    name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
                    var footer=Txt(Bank.Filter.Active?entry.Box.Name:a.Nickname??"—",12,P.Soft);
                    footer.TextWrapping=TextWrapping.NoWrap;footer.TextTrimming=TextTrimming.CharacterEllipsis;
                    int.TryParse(a.Species,out var n);
                    var sprite=SpriteImage(n,entry.Species,a.Form,a.Shiny==true,48,a.Gender);
                    KeyModifiers mods=KeyModifiers.None;
                    void PickMember()
                    {
                        Bank.Select(entry.Id,order,(mods&(KeyModifiers.Meta|KeyModifiers.Control))!=0,mods.HasFlag(KeyModifiers.Shift));
                        mods=KeyModifiers.None;
                        Details();
                    }
                    cell=Press(Stack(2,top,sprite,name,footer,marker),$"{entry.Species}, {a.Nickname}, slot {slot.Position}, {legality.Status.Label()}",PickMember,framed:true);
                    cell.AddHandler(PointerPressedEvent,(_,e)=>mods=e.KeyModifiers,Avalonia.Interactivity.RoutingStrategies.Tunnel);
                    cell.KeyDown+=(_,e)=>mods=e.KeyModifiers;
                    if(locating.BankId==entry.Id)
                        Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
                            cell.Focus();
                            cell.BringIntoView();
                        },Avalonia.Threading.DispatcherPriority.Loaded);
                    DragMember(cell,entry.Id,PickMember);
                    DropHere(cell,entry.Box.Id,slot.Id);
                    MenuItem Item(string title,Action click)
                    {
                        var item=new MenuItem{Header=title};
                        item.Click+=(_,_)=>{if(!Bank.Selected.Contains(entry.Id)){mods=KeyModifiers.None;PickMember();}click();};
                        return item;
                    }
                    cell.ContextMenu=new ContextMenu {Items={
                        Item("Remove from Bank…",()=>BankAction(RemoveMembers)),
                        Item("Release…",()=>BankAction(ReleaseMembers)),
                        Item("Move…",()=>BankAction(()=>MoveSelection())),
                        Item(entry.Identity.Favorite?"Remove favorite":"Favorite",()=>Favorite(!entry.Identity.Favorite)),
                        Item("Set tags…",()=>BankAction(Tags)),Item("Export…",()=>BankAction(ExportSelection))}};
                    selected.PropertyChanged+=(_,e)=>{
                        if(e.Property==TextBlock.TextProperty)cell.Background=Ink(Bank.Selected.Contains(entry.Id)?P.Selection:P.Surface);
                    };
                }
                cell.Padding=new Thickness(8,4);
                cell.MinHeight=144;
                cell.Margin=new Thickness(0,0,4,4);
                cell.KeyDown+=(_,e)=>{
                    int offset=e.Key switch {Key.Left=>-1,Key.Right=>1,Key.Up=>-columns,Key.Down=>columns,_=>0};
                    if(e.Key==Key.Escape){Bank.Clear();Details();e.Handled=true;}
                    if(e.Key==Key.A && (e.KeyModifiers&(KeyModifiers.Control|KeyModifiers.Meta))!=0)
                    { Bank.Clear();Bank.Selected.AddRange(order);Details();e.Handled=true; }
                    if(offset==0 || index+offset<0 || index+offset>=controls.Count)return;
                    controls[index+offset].Focus();
                    if(e.KeyModifiers.HasFlag(KeyModifiers.Shift) && cells[index+offset].Member is {} member)
                    {Bank.Select(member.Id,order,range:true);Details();}
                    e.Handled=true;
                };
                Grid.SetColumn(cell,i%columns);Grid.SetRow(cell,i/columns);
                controls.Add(cell);grid.Children.Add(cell);
            }
            Details();
        }
        var field=Search("Search all boxes · species, nickname or tag",query=>{
            if(Bank.Filter.Text==query)return;
            Bank.Filter=Bank.Filter with {Text=query};
            Bank.Clear();Fill();viewport.Offset=default;
        });
        field.Text=Bank.Filter.Text;
        Fill();
        var bar=Columns("*,Auto,Auto",nav,Command("Rename",()=>BankAction(RenameBox)),Command("Delete",()=>BankAction(DeleteBox)));
        var summary=Columns("*,Auto",Caption($"{box.Name}  ·  {entries.Count(e=>e.Box.Id==box.Id)}/{box.Slots.Length}"),label);
        var filter=Columns("*,8,Auto",field,new Border(),Command(Bank.Filter.Active?"Filtered · sort":"Filter & sort",()=>BankAction(Filters),selected:Bank.Filter.Active));
        var header=Stack(12,bar,filter,summary,new Border());
        var content=Above(header,viewport);
        return Above(Stack(12,Columns("*,Auto",DisplayText("Pokémon Bank",30),Stamp($"{entries.Length} stored",P.Accent)),new Border()),
            Columns(compact?"*,12,216":"*,16,280",content,new Border(),Scroll(inspector)));
    }

    async Task Filters()
    {
        var entries=Bank.Entries();
        var f=Bank.Filter;
        ComboBox FilterPicker(string name,IEnumerable<string> choices,string? value)
        {
            var options=new[]{"Any "+name}.Concat(choices.Distinct().Order()).ToArray();
            return Options(name,options,Math.Max(0,Array.IndexOf(options,value)));
        }
        var game=FilterPicker("game",entries.Select(x=>x.Game),f.Game);
        var gen=FilterPicker("generation",entries.Select(x=>x.Rep.Format.Generation?.ToString()??"Unknown"),f.Generation);
        var gender=FilterPicker("gender",entries.Select(x=>x.A.Gender??"Unknown"),f.Gender);
        var shiny=FilterPicker("shiny status",["Regular","Shiny","Unknown"],f.Shiny);
        string[] sorts=["Slots","National №","Level","Newest"];
        var sort=Options("Order",sorts,Array.IndexOf(sorts,f.Order));
        var stars=new CheckBox {Content="Favorites only",IsChecked=f.Favorites};
        var reset=new CheckBox {Content="Clear search and return to physical slots"};
        if(!await Ask("Filter & sort all boxes",Stack(12,game,gen,gender,Columns("*,8,24",shiny,new Border(),Info(HelpTopic.Shiny)),sort,stars,reset),"Apply",520))return;
        string? Choice(ComboBox c)=>c.SelectedIndex<=0?null:c.SelectedItem as string;
        Bank.Filter=reset.IsChecked==true?new():new(f.Text,Choice(game),Choice(gen),Choice(gender),Choice(shiny),
            stars.IsChecked==true,sorts[sort.SelectedIndex]);
        Bank.Clear();Draw();
    }
}
