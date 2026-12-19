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
    BankModel Bank=>vm.Bank;

    async void BankAction(Func<Task> action)
    {
        try { await action(); }
        catch(Exception ex) { vm.Run(()=>{}, "Bank · "+ex.Message); }
    }

    async Task<bool> Ask(string title,Control content,string accept,int height=360,Action<Button>? configure=null,bool scrollBody=true,string cancel="Cancel")
    {
        var dialog=new Window
        {
            Width=584, Height=height, MinWidth=460, MinHeight=240,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Title=title, Background=Ink(P.Ground), RequestedThemeVariant=RequestedThemeVariant
        };
        var buttons=Row(Small,Command(cancel,()=>dialog.Close(false)),
            Command(accept,()=>dialog.Close(true),primary:true));
        configure?.Invoke((Button)buttons.Children[1]);
        buttons.HorizontalAlignment=HorizontalAlignment.Right;
        buttons.Margin=new Thickness(0,12,0,0);
        DockPanel.SetDock(buttons,Dock.Bottom);
        dialog.Content=Box(new DockPanel {Children={buttons,scrollBody?Scroll(Stack(Gap,Txt(title,20,bold:true),content)):content}},20,P.Ground);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)dialog.Close(false);};
        return await dialog.ShowDialog<bool>(this);
    }

    TextBox Input(string name,string text)
    {
        var field=new TextBox {Text=text,Watermark=name,MinHeight=36};
        AutomationProperties.SetName(field,name);
        return field;
    }

    ComboBox Options(string label,string[] values,int selected=0)
    {
        var combo=new ComboBox {ItemsSource=values,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
        AutomationProperties.SetName(combo,label);
        return combo;
    }

    async Task NewBox()
    {
        var name=Input("Box name",$"Box {Bank.Boxes.Length+1:D2}");
        var capacity=Input("Slot capacity","30");
        if(!await Ask("Create storage box",Stack(8,Txt("Name"),name,Txt("Capacity · 1–1000 slots"),capacity),"Create"))return;
        if(!int.TryParse(capacity.Text,out int count))throw new ArgumentException("Enter a whole number of slots.");
        Bank.Create(name.Text??"",count);
        vm.BankChanged("Created "+Bank.Box!.Name);
    }

    async Task RenameBox()
    {
        var name=Input("Box name",Bank.Box!.Name);
        if(!await Ask("Rename box",name,"Rename",260))return;
        Bank.Rename(name.Text??"");
        vm.BankChanged("Renamed box");
    }

    async Task DeleteBox()
    {
        var current=Bank.Box!;
        var entries=Bank.Entries();
        int count=entries.Count(e=>e.Box.Id==current.Id);
        if(count>0)
        {
            var targets=Bank.Boxes.Where(b=>b.Id!=current.Id && b.Slots.Length-entries.Count(e=>e.Box.Id==b.Id)>=count).ToArray();
            if(targets.Length==0)throw new InvalidOperationException($"Create a box with {count} free slots or move the occupants first.");
            var select=Options("Relocate to",targets.Select(b=>b.Name).ToArray());
            if(!await Ask("Relocate and delete?",Stack(12,Txt($"Move all {count} Pokémon from {current.Name} to the box below, then delete the empty box."),select),"Move and delete",300))return;
            Bank.RelocateAndDelete(targets[select.SelectedIndex].Id);
            vm.BankChanged($"Moved {count} Pokémon and deleted {current.Name}");
            return;
        }
        if(!await Ask("Delete empty box?",Txt(current.Name+" will leave the Bank. Historical locations are retained."),"Delete",260))return;
        Bank.Delete();
        vm.BankChanged("Deleted empty box");
    }

    async Task RemoveMembers()
    {
        var selected=Bank.Entries().Where(e=>Bank.Selected.Contains(e.Id)).ToArray();
        var names=string.Join(", ",selected.Take(4).Select(e=>e.Heading))+(selected.Length>4?"…":"");
        if(!await Ask($"Remove {selected.Length} from Bank?",Stack(12,Txt(names,16,bold:true),
            Txt("Free these slots. Restore brings the records back with their history. Working saves stay unchanged.")),"Remove",320))return;
        Bank.Remove();
        vm.BankChanged("Removed from Bank · available in Restore");
    }

    async Task ReleaseMembers()
    {
        var members=Bank.Entries().Where(e=>Bank.Selected.Contains(e.Id)).ToArray();
        var list=Stack(8,Txt("This permanently removes the selected Bank records and their history. Restore cannot bring them back. Saves and existing backups stay unchanged.",14,P.Soft));
        foreach(var e in members)list.Children.Add(Txt($"{e.Heading} · {e.Box.Name} / {e.Slot.Position}",15,bold:true));
        if(!await Ask($"Release {members.Length} Pokémon?",list,"Release permanently",380))return;
        Bank.Release(members.Select(e=>e.Id).ToArray());
        vm.BankChanged($"Released {members.Length} Pokémon");
    }

    async Task RestoreMember()
    {
        var items=Bank.Removed();
        var picker=Options("Removed Pokémon",items.Select(r=>$"{Bank.Species(r.Attributes)} · {r.Attributes.Nickname} · {SourceName(r.Source)}").ToArray());
        var action=Options("Action",["Restore to "+Bank.Box!.Name,"Release permanently…"]);
        if(!await Ask("Removed Pokémon",Stack(12,picker,action),"Continue",300))return;
        var item=items[picker.SelectedIndex];
        if(action.SelectedIndex==1)
        {
            if(!await Ask("Release this Pokémon?",Stack(8,Txt($"{Bank.Species(item.Attributes)} · {item.Attributes.Nickname}",16,bold:true),
                Txt("The Bank record and history will be deleted. Restore cannot undo this. Saves and backups stay separate.")),"Release permanently",300))return;
            Bank.Release([item.PokemonId]);
            vm.BankChanged("Released Pokémon");
            return;
        }
        Bank.Restore(item.PokemonId);
        vm.BankChanged("Restored to Bank");
    }

    async Task CleanupBackups()
    {
        if(await Ask("Clean up legacy backups?",Txt("Remove verified older hash-named revisions of this collection in the archive folder. Keep the active archive and its verified previous copy. Unrecognized files stay untouched."),"Clean up",300))
            vm.Run(vm.Cleanup);
    }

    async Task Tags()
    {
        var members=Bank.Graph.Pokemon.Where(x=>Bank.Selected.Contains(x.Id)).ToArray();
        var tags=Input("Tags",members.Length==1?string.Join(", ",members[0].Tags??[]):"");
        if(!await Ask("Set tags",Stack(8,Txt($"Replace tags on {members.Length} selected Pokémon. Separate tags with commas. Leave blank to clear."),tags),"Apply",300))return;
        Bank.Tags(tags.Text??"");
        vm.BankChanged("Updated tags");
    }

    void Favorite(bool value)
    {
        vm.Run(()=>Bank.Favorite(value),value?"Added to favorites":"Removed from favorites");
    }

    async Task MoveSelection(Guid? destination=null, Guid? start=null)
    {
        var boxes=Bank.Boxes;
        var index=Array.FindIndex(boxes,b=>b.Id==(destination??Bank.Box!.Id));
        var entries=Bank.Entries();
        var select=Options("Destination",boxes.Select(b=>$"{b.Name} · {b.Slots.Length-entries.Count(e=>e.Box.Id==b.Id)} free").ToArray(),index);
        var slot=Input("Destination slot","");
        var preview=new ContentControl();
        int position=0;
        BankEntry? other=null;
        void Preview()
        {
            if(select.SelectedIndex<0)return;
            var target=boxes[select.SelectedIndex];
            if(!int.TryParse(slot.Text,out position) || position<1 || position>target.Slots.Length)
            {
                position=0;
                preview.Content=Txt($"Choose a slot from 1 to {target.Slots.Length}.",14,P.Accent);
                return;
            }
            other=Bank.Preview(target.Id,position);
            if(other==null)
            {
                preview.Content=Stack(8,Stamp("Empty",P.Good),Txt("Moves start here and skip occupied slots."));
                return;
            }
            int.TryParse(other.A.Species,out int species);
            var details=Stack(4,Stamp("Occupied",P.Accent),Txt(other.Heading,18,bold:true));
            if(other.Summary.Length>0)details.Children.Add(Txt(other.Summary));
            if(other.Origin.Length>0)details.Children.Add(Txt(other.Origin,14,P.Soft));
            preview.Content=Columns("96,*",SpriteImage(species,other.Species,other.A.Form,other.A.Shiny==true,80,other.A.Gender),details);
        }
        void Suggest(Guid? preferred)
        {
            if(select.SelectedIndex<0)return;
            var target=boxes[select.SelectedIndex];
            slot.Text=(target.Slots.FirstOrDefault(s=>preferred!=null?s.Id==preferred:entries.All(e=>e.Slot.Id!=s.Id))?.Position??1).ToString();
            Preview();
        }
        select.SelectionChanged+=(_,_)=>Suggest(null);
        slot.TextChanged+=(_,_)=>Preview();
        Suggest(start);
        if(!await Ask($"Move {Bank.Selected.Count} Pokémon",Stack(8,Txt("Destination box"),select,
            Txt("Starting slot"),slot,preview),"Continue",440))return;
        Preview();
        var target=boxes[select.SelectedIndex];
        if(position==0)throw new ArgumentException("Choose a valid slot.");
        if(other!=null)
        {
            if(Bank.Selected.Count!=1 || Bank.Selected.Contains(other.Id))
                throw new InvalidOperationException("Swap requires two different Pokémon. Select one to move.");
            var member=entries.Single(e=>e.Id==Bank.Selected.Single());
            if(!await Ask("Swap Pokémon?",Stack(8,Txt($"{member.Heading} → {target.Name} / {position}"),
                Txt($"{other.Heading} → {member.Box.Name} / {member.Slot.Position}")),"Swap",280))return;
            Bank.Swap(other);
            vm.BankChanged("Swapped Pokémon");
            return;
        }
        Bank.Move(target.Id,target.Slots[position-1].Id);
        vm.BankChanged("Moved selection to "+target.Name);
    }

    async Task ImportSave()
    {
        if(vm.Saves.Length==0)throw new InvalidOperationException("Import a supported international save in Saves first.");
        var choose=Options("Source save",vm.Saves.Select(s=>$"{TitleOf(s)} · {s.Info.Trainer} · {s.Info.Filename}").ToArray(),
            Math.Max(0,Array.IndexOf(vm.Saves,vm.Selected)));
        var mode=Options("Action",["Move from working save","Copy from original"]);
        if(!await Ask("From Save Library",Stack(12,choose,Columns("*,8,24",mode,new Border(),Info(HelpTopic.Working)),Txt("Move changes the working save only. Copy leaves both saves unchanged.")),"Review Pokémon",350))return;
        var id=vm.Saves[choose.SelectedIndex].Info.Id;
        if(mode.SelectedIndex==0)await ReviewMove(Bank.WorkingSource(id));
        else await Review(Bank.Source(id));
    }

    async Task MoveInspected(Metadata save,Monster member,PokemonDetails details)
    {
        var id=Bank.WorkingMember(save.Id,member);
        var entries=Bank.Entries();
        var stored=entries.FirstOrDefault(e=>e.Id==id);
        var source=SourceName(new SourceSlot(save.Id,member.Box,member.Slot));
        var pane=Stack(12,Columns("100,*",
            SpriteImage(member.Species,member.Name,member.Form,member.Shiny,96,details.A.Gender),
            Stack(5,Txt(details.Heading,18,bold:true),Txt(details.Summary),Code(save.Filename+" · "+source))));
        var available=Bank.Boxes.Select(box=>(box,free:box.Slots.Length-entries.Count(e=>e.Box.Id==box.Id)))
            .Where(x=>x.free>0).ToArray();
        ComboBox? destination=null;
        if(stored!=null)
            pane.Children.Add(Txt($"Already in {stored.Box.Name} · slot {stored.Slot.Position:D2}. The Bank entry stays there.",15,P.Good));
        else if(available.Length==0)
        {
            if(!await Ask("No free Bank slots",Txt("Create a box to store this Pokémon, then confirm the move."),"New box",260))return;
            int before=Bank.Boxes.Length;
            await NewBox();
            if(Bank.Boxes.Length>before)
                await MoveInspected(save,member,details);
            return;
        }
        else
        {
            destination=Options("Destination box",available.Select(x=>$"{x.box.Name} · {x.free} free").ToArray(),
                Math.Max(0,Array.FindIndex(available,x=>x.box.Id==Bank.Box?.Id)));
            pane.Children.Add(Stack(6,Txt("Destination box",14,bold:true),destination));
        }
        pane.Children.Add(Txt("This removes the Pokémon from the working save. The original save stays intact.",14,P.Soft));
        if(!await Ask("Move to Bank",pane,"Confirm move",420))return;
        var target=stored?.Box??available[destination!.SelectedIndex].box;
        Bank.MoveFromSave([id],target.Id);
        vm.BankChanged($"{details.Heading} moved to {target.Name} · Working save updated");
    }

    async Task ReviewMove(Candidate[] items)
    {
        var box=Bank.Box!;
        var entries=Bank.Entries().ToDictionary(e=>e.Id);
        int free=box.Slots.Length-entries.Values.Count(e=>e.Box.Id==box.Id);
        var search=Input("Search species or nickname","");
        var count=Txt("",14,bold:true);
        var hint=Txt("",13,P.Accent);
        var list=Stack(4);
        var scroll=Scroll(list);
        var rows=items.Select(c=>{
            var a=c.Attributes;
            var species=Bank.Species(a);
            var name=string.IsNullOrWhiteSpace(a.Nickname)||species.Equals(a.Nickname,StringComparison.OrdinalIgnoreCase)
                ?species:$"{a.Nickname} · {species}";
            var slot=c.Source!;
            var level=a.Level is int n?$"   ·   Lv. {n}":"";
            var details=Stack(2,Txt(name,15,bold:true),Txt($"Slot {slot.Slot:D2}{level}"+(a.Shiny==true?"   ·   ★ Shiny":""),13,P.Soft));
            details.VerticalAlignment=VerticalAlignment.Center;
            entries.TryGetValue(c.Capture!.Value,out var stored);
            if(stored!=null)details.Children.Add(Txt($"Already in Bank · stays in {stored.Box.Name}, slot {stored.Slot.Position}",13,P.Good));
            else if(Bank.Matches(c).Length>0)details.Children.Add(Txt("Identical data in Bank · moves separately",13,P.Soft));
            int.TryParse(a.Species,out int number);
            var sprite=SpriteImage(number,species,a.Form,a.Shiny==true,56,a.Gender);
            var check=new CheckBox {
                Content=Columns("76,*",sprite,details),HorizontalAlignment=HorizontalAlignment.Stretch,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,Foreground=Ink(P.Text)
            };
            AutomationProperties.SetName(check,$"{name}{level} · {SourceName(slot)}");
            var row=Box(check,4,P.Surface);
            return (check,c,row,name,group:slot.Box,needsSlot:stored==null);
        }).ToArray();
        var groups=rows.GroupBy(r=>r.group).Select(g=>{
            var header=Txt(g.Key==0?"Party":$"PC · Box {g.Key:D2}",14,P.Soft,true);
            header.Margin=new Thickness(0,10,0,2);
            list.Children.Add(header);
            foreach(var r in g)list.Children.Add(r.row);
            return (header,g);
        }).ToArray();
        var empty=Txt("No Pokémon found",14,P.Soft);
        list.Children.Add(empty);
        void Filter()
        {
            var query=search.Text?.Trim()??"";
            foreach(var r in rows)r.row.IsVisible=r.name.Contains(query,StringComparison.OrdinalIgnoreCase);
            foreach(var group in groups)group.header.IsVisible=group.g.Any(r=>r.row.IsVisible);
            empty.IsVisible=!rows.Any(r=>r.row.IsVisible);
            scroll.Offset=default;
        }
        search.TextChanged+=(_,_)=>Filter();
        Filter();
        var clear=Command("Clear selection",()=>{
            foreach(var r in rows)if(r.check.IsChecked==true)r.check.IsChecked=false;
        });
        var headerPane=Stack(6,Txt("Move to "+box.Name,20,bold:true),
            Txt("Selected Pokémon leave the working save. The original stays intact.",13,P.Soft),
            search,Columns("*,Auto",count,clear),hint);
        void Configure(Button move)
        {
            void Update()
            {
                int total=rows.Count(r=>r.check.IsChecked==true);
                int needed=rows.Count(r=>r.check.IsChecked==true&&r.needsSlot);
                bool last=rows.Any(r=>r.group==0)&&!rows.Any(r=>r.group==0&&r.check.IsChecked!=true);
                count.Text=$"{total} selected · {free} free in Bank box";
                hint.Text=last?"Keep at least one Pokémon in your party.":needed>free?$"Select {needed-free} fewer Pokémon that need a slot.":"";
                hint.IsVisible=last||needed>free;
                clear.IsEnabled=total>0;
                move.IsEnabled=total>0&&!hint.IsVisible;
            }
            foreach(var r in rows)r.check.IsCheckedChanged+=(_,_)=>{
                r.row.Background=Ink(r.check.IsChecked==true?P.Selection:P.Surface);
                Update();
            };
            Update();
        }
        if(!await Ask("Move from working save",Above(headerPane,scroll),"Move selected",620,Configure,scrollBody:false))return;
        var ids=rows.Where(x=>x.check.IsChecked==true).Select(x=>x.c.Capture!.Value).ToArray();
        Bank.MoveFromSave(ids);
        vm.BankChanged($"Moved {ids.Length} · export the working save in Analyzer");
    }

    async Task ImportFiles()
    {
        var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Pokémon files · .pk1, .pk3, .ek3, .pk4, .ek4, .pk5, .ek5, .pk6, .ek6, .pk7, .ek7",AllowMultiple=true});
        if(files.Count>0)await Review(files.Select(f=>Bank.File(f.TryGetLocalPath()??throw new IOException("Choose a local file."))).ToArray());
    }

    static string SourceName(SourceSlot? slot)=>slot==null?"Standalone":
        (slot.Box==0?"Party":$"Box {slot.Box:D2}")+$" · slot {slot.Slot:D2}";

    async Task Review(Candidate[] items)
    {
        var choices=new List<(CheckBox Include,Candidate Item,ComboBox? Link,PokemonRepresentation[] Matches)>();
        var list=Stack(12,Txt($"Destination · {Bank.Box!.Name}",16,bold:true),
            Txt("Check entries to store. Matching bytes do not prove identity. Linking adds an observation to the chosen record and preserves its current slot if stored.",14,P.Soft));
        var all=new CheckBox{Content="Select all available"};
        list.Children.Add(all);
        var seen=items.GroupBy(x=>x.Hash).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        foreach(var item in items)
        {
            var a=item.Attributes;
            var title=$"{Bank.Species(a)} · {a.Nickname} · {SourceName(item.Source)}";
            bool stored=item.Capture is Guid id && Bank.Graph.Current(id).Kind!="Archive";
            var include=new CheckBox {Content=title,IsEnabled=!stored};
            list.Children.Add(Rule());
            list.Children.Add(include);
            list.Children.Add(Code($"{item.Filename} · OT {a.Trainer} · {a.TrainerId}"));
            if(stored){list.Children.Add(Txt("Already in the Bank or a working save",13,P.Good));continue;}
            var matches=Bank.Matches(item).Where(r=>r.Format.Id==item.Format.Id).DistinctBy(r=>r.PokemonId).ToArray();
            ComboBox? link=null;
            if(matches.Length>0 || seen.Contains(item.Hash))
            {
                list.Children.Add(Code("Duplicate bytes · "+item.Hash[..12],P.Accent));
                if(matches.Length>0)
                {
                    string Describe(PokemonRepresentation r)
                    {
                        var stored=Bank.Entries().FirstOrDefault(x=>x.Id==r.PokemonId);
                        var location=stored==null?SourceName(r.Source):$"{stored.Box.Name} / {stored.Slot.Position}";
                        return $"Link · {r.Attributes.Nickname} · {location} · {r.PokemonId.ToString()[..8]}";
                    }
                    link=Options("Duplicate decision",["Keep separate",..matches.Select(Describe)]);
                    list.Children.Add(link);
                }
                else list.Children.Add(Txt("Repeated in this batch. Import separately to link a later observation.",13,P.Soft));
            }
            choices.Add((include,item,link,matches));
        }
        if(choices.Count==0)throw new InvalidOperationException("No unstored Pokémon in this source.");
        all.IsCheckedChanged+=(_,_)=>{foreach(var c in choices)c.Include.IsChecked=all.IsChecked;};
        if(!await Ask("Review Bank import",list,"Import selected",580))return;
        var batch=choices.Where(c=>c.Include.IsChecked==true).Select(c=>new Deposit(c.Item,
            c.Link is {SelectedIndex:>0} link?c.Matches[link.SelectedIndex-1].Id:null)).ToArray();
        Bank.Import(batch);
        vm.BankChanged($"Imported {batch.Length} observations");
    }

    async Task ExportSelection()
    {
        var format=Options("Export format",["Exact archived bytes (.bin or original file)","Standalone .pk1, .pk3, .pk4, .pk5, .pk6 or .pk7","Encrypted .ek4, .ek5, .ek6 or .ek7"]);
        var pane=Stack(12,format,Explain(Txt("Representation",15,bold:true),HelpTopic.Representation),Txt("Choose exact bytes for preservation. DS and 3DS exports keep the party or PC record size. Each batch gets a new folder.",14,P.Soft));
        var choices=new List<(ComboBox Selector,PokemonRepresentation[] Reps)>();
        foreach(var id in Bank.Selected)
        {
            var reps=Bank.Graph.Representations.Where(r=>r.PokemonId==id).ToArray();
            var select=Options("Representation",reps.Select(r=>$"{r.Kind} · {r.Format.Id} · {r.Id.ToString()[..8]}").ToArray());
            pane.Children.Add(Txt(Bank.Species(reps[0].Attributes)+" · "+reps[0].Attributes.Nickname));
            pane.Children.Add(select);
            choices.Add((select,reps));
        }
        if(!await Ask("Export Pokémon",pane,"Choose folder",480))return;
        var paths=await StorageProvider.OpenFolderPickerAsync(new(){Title="Choose a parent folder for the new export",AllowMultiple=false});
        if(paths.FirstOrDefault()?.TryGetLocalPath() is not string folder)return;
        var path=Bank.Export(choices.Select(c=>c.Reps[c.Selector.SelectedIndex].Id).ToArray(),format.SelectedIndex==1,folder,format.SelectedIndex==2);
        vm.BankChanged("Verified export · "+path);
    }
}
