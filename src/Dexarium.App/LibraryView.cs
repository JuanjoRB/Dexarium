using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Dexarium.Domain;
using Dexarium.Presentation;
using System.Numerics;
namespace Dexarium.App;

public sealed partial class Shell
{
    TextBox Search(string hint,Action<string> filter)
    {
        var box=new TextBox { Watermark=hint,MinHeight=36,Padding=new Thickness(12,8),FontSize=18,
            Background=Ink(P.Surface),Foreground=Ink(P.Text),BorderBrush=Ink(P.Soft),CornerRadius=new CornerRadius(3)};
        AutomationProperties.SetName(box,hint);
        box.TextChanged+=(_,_)=>filter(box.Text?.Trim()??"");
        search=box;
        return box;
    }
    readonly SaveViewPreference saveViewPreference;
    SaveView saveView,defaultSaveView;

    Button DefaultViewButton(SaveView view)=>Command(view.ToString(),()=>vm.Run(()=>
    {
        saveViewPreference.Store(view);
        defaultSaveView=saveView=view;
    },"Default Saves view updated."),selected:defaultSaveView==view);
    string saveQuery="";
    static bool Alola(Analysis a)=>a.Format.StartsWith("3ds7-");
    static int BadgeCount(Analysis a)=>a.Format is "gb-gs" or "gb-c" or "ds-hgss"?16:8;
    void SaveActions(Button button,Metadata info)
    {
        var remove=new MenuItem {Header="Remove save…"};
        remove.Click+=(_,_)=>BankAction(()=>RemoveSave(info));
        var delete=new MenuItem {Header="Delete permanently…"};
        delete.Click+=(_,_)=>BankAction(()=>DeleteSave(info));
        button.ContextMenu=new ContextMenu {Items={remove,delete}};
    }
    Control LibraryView()
    {
        Button Mode(SaveView mode)=>Command(mode.ToString(),()=>{saveView=mode;Draw();},selected:saveView==mode);
        var toggle=Row(4,Mode(SaveView.List),Mode(SaveView.Grid),Mode(SaveView.Atlas));
        if(saveView==SaveView.Atlas)return AtlasView(toggle);
        if(vm.Saves.Length==0)return Above(Columns("*,Auto",DisplayText("Saves"),toggle),
            Scroll(Box(EmptyLibrary(),20)));
        bool gridView=saveView==SaveView.Grid;
        var list=Stack(0);
        void Refresh(string query)
        {
            list.Children.Clear();
            saveQuery=query;
            var grid=new WrapPanel();
            var widths=compact?"2.2*,*,*,*,24":"2.4*,1.3*,1.1*,*,1.2*,24";
            Control Cells(params Control[] cells) => Columns(widths,compact?cells.Where((_,i)=>i!=4).ToArray():cells);
            if(gridView)list.Children.Add(grid);
            else list.Children.Add(Box(Cells(Stamp("Game"),Stamp("Trainer"),Explain(Txt("Caught",14,P.Soft,true),HelpTopic.Caught),Stamp("Badges"),Explain(Txt("Original",14,P.Soft,true),HelpTopic.Original),new Border()),12,P.Surface));
            foreach(var s in vm.Saves)
            {
                var a=vm.Details(s);
                if(!string.Join(" ",TitleOf(s),s.Info.Filename,s.Info.Trainer,string.Join(" ",s.Info.Aliases??[])).Contains(query,StringComparison.OrdinalIgnoreCase))continue;
                var game=Columns("48,*",GameIcon(s.Info,40),
                    Stack(4,DisplayText(TitleOf(s),20),Code(s.Info.Filename)));
                if(gridView)
                {
                    var item=Press(Stack(12,game,Rule(),Pair(a.Trainer,a.PlayTime),
                        Pair("Seen / caught",$"{a.Dex.Count(x=>x.Seen)} / {a.Dex.Count(x=>x.Owned)}"),
                        Alola(a)?Pair("Party",a.Pokemon.Count(m=>m.Box==0).ToString()):Pair("Badges",$"{BitOperations.PopCount((uint)a.Badges)}/{BadgeCount(a)}"),State("Verified")),
                        $"Analyze {TitleOf(s)}, {a.Trainer}, {s.Info.Filename}",()=>vm.Run(()=>vm.Inspect(s)),framed:true);
                    SaveActions(item,s.Info);
                    item.Width=compact?264:232;
                    item.Margin=new Thickness(0,0,12,12);
                    grid.Children.Add(item);
                    continue;
                }
                var row=Cells(game,Stack(4,Txt(a.Trainer,14,bold:true),Caption(a.PlayTime)),
                    Stack(4,Caption($"{a.Dex.Count(x=>x.Owned)}/{a.Dex.Length}",P.Text),Txt($"{a.Dex.Count(x=>x.Seen)} seen",13,P.Soft)),
                    Alola(a)?Caption("Alola"):Caption($"{BitOperations.PopCount((uint)a.Badges)}/{BadgeCount(a)}",P.Text),State("Verified"),Mark("right"));
                var b=Press(row,$"Analyze {TitleOf(s)}, {a.Trainer}, {s.Info.Filename}",()=>vm.Run(()=>vm.Inspect(s)));
                SaveActions(b,s.Info);
                b.Padding=new Thickness(12,16);
                list.Children.Add(b);list.Children.Add(Rule());
            }
            if(list.Children.Count==1 && grid.Children.Count==0)list.Children.Add(Box(Txt("No saves match this search.",14,P.Soft),16));
        }
        var field=Search("Search trainer, game or filename    ⌘F",Refresh);
        field.Text=saveQuery;
        Refresh(saveQuery);
        var top=Stack(16,Columns("*,Auto",DisplayText("Saves"),Stamp("Game library",P.Accent)),
            Columns("*,12,Auto",field,new Border(),toggle),new Border());
        return Above(top,Scroll(Stack(Gap,list,State("Originals verified at archive load"),
            Txt("Select a save to analyze it. Drop a .srm, .sav, .dsv or Checkpoint main file here to import.",14,P.Soft))));
    }

    Button Slot(Monster m,Action<Monster,Button> inspect)
    {
        var cell=Box(Stack(4,SpriteImage(m.Species,m.Name,m.Form,m.Shiny,64,m.Observations?.Gender),Txt(m.Name,14,bold:true),
            Caption(m.Nickname),Caption($"#{m.Species:D3} · {m.Slot:D2}",m.Shiny?P.Accent:P.Soft)),8,P.Surface,true);
        if(m.Shiny)((StackPanel)cell.Child!).Children.Add(Txt("Shiny DVs",13,P.Accent));
        var button=Press(cell,$"Inspect {m.Name}, {m.Nickname}, slot {m.Slot}",()=>{});
        button.Padding=new Thickness(1);
        button.Click+=(_,_)=>inspect(m,button);
        return button;
    }
    Control Slots(IEnumerable<Monster> members,Action<Monster,Button> inspect,Dictionary<(int,int),Button> buttons)
    {
        int count=compact?4:Bounds.Width>=1320?6:Bounds.Width>=1140?4:3;
        var grid=new Grid { ColumnDefinitions=new ColumnDefinitions(string.Join(",",Enumerable.Repeat("*",count))) };
        int i=0;
        foreach(var m in members)
        {
            if(i%count==0)grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var c=Slot(m,inspect);buttons.Add((m.Box,m.Slot),c);c.Margin=new Thickness(0,0,8,8);
            Grid.SetRow(c,i/count);Grid.SetColumn(c,i%count);
            grid.Children.Add(c);i++;
        }
        return grid;
    }
    Control Analyzer()
    {
        var a=vm.Report!;
        var info=vm.Selected!.Info;
        var party=a.Pokemon.Where(x=>x.Box==0).ToArray();
        var inspector=new ContentControl {HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        var page=new Grid();
        Button? selected=null;
        void InspectSlot(Monster m,Button button)
        {
            if(selected!=null)selected.Background=Ink("Transparent");
            selected=button;
            button.Background=Ink(P.Accent);
            var attributes=m.Observations??new Attributes(m.Species.ToString(),m.Form,Nickname:m.Nickname,Shiny:m.Shiny);
            var location=SourceName(new SourceSlot(info.Id,m.Box,m.Slot));
            var details=new PokemonDetails(m.Name,attributes);
            Control? action=null;
            if(Bank.Enabled)
            {
                var move=Command("Move to Bank",()=>BankAction(()=>MoveInspected(info,m,details)),primary:true);
                if(m.Box==0 && party.Length==1)
                {
                    move.IsEnabled=false;
                    action=Stack(4,move,Txt("Keep at least one Pokémon in your party.",13,P.Soft));
                }
                else action=move;
                if(!m.IsEgg && vm.CheckSlot(m).Status!=LegalityStatus.Unavailable)action=Stack(6,Command("Edit Pokémon",()=>BankAction(()=>
                    EditPokemon(Bank.EditSlot(new SourceSlot(info.Id,m.Box,m.Slot))))),action);
            }
            var detail=PokemonInspector(details,TitleOf(vm.Selected),location,m.Training,vm.CheckSlot(m),saveAction:action);
            if(compact)
            {
                page.Children[0].IsVisible=false;
                inspector.IsVisible=true;
                inspector.Content=Above(Command("Back to save",()=>{
                    inspector.IsVisible=false;
                    page.Children[0].IsVisible=true;
                    button.Focus();
                }),Scroll(detail));
            }
            else inspector.Content=Scroll(detail);
        }
        var buttons=new Dictionary<(int,int),Button>();
        var boxes=new Dictionary<int,Expander>();
        void Reveal(SourceSlot slot)
        {
            var member=a.Pokemon.Single(m=>m.Box==slot.Box && m.Slot==slot.Slot);
            if(slot.Box>0)boxes[slot.Box].IsExpanded=true;
            var button=buttons[(slot.Box,slot.Slot)];
            InspectSlot(member,button);
            if(!compact)Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
                button.Focus();
                button.BringIntoView();
            },Avalonia.Threading.DispatcherPriority.Loaded);
        }
        var badges=BitOperations.PopCount((uint)a.Badges);
        var pc=a.Pokemon.Where(x=>x.Box>0).ToArray();
        var trainer=Stack(8,Stamp("Trainer",P.Accent),Txt(a.Trainer,20,bold:true),Code($"ID {a.TrainerId:D5} · {a.PlayTime}"));
        var gym=Stack(8,Stamp("Badges"),Txt($"{badges} / {BadgeCount(a)}",20,bold:true));
        var pins=new WrapPanel();
        for(int i=0;i<BadgeCount(a);i++)pins.Children.Add(new Border { Width=16,Height=12,Margin=new Thickness(2),Background=Ink((a.Badges&(1<<i))!=0?P.Accent:P.Line) });
        gym.Children.Add(pins);
        var dex=Stack(8,Explain(Stamp("Pokédex"),HelpTopic.Caught),Txt($"{a.Dex.Count(x=>x.Owned)} caught",20,bold:true),Explain(Caption($"{a.Dex.Count(x=>x.Seen)} seen / {a.Dex.Length}"),HelpTopic.Seen));
        var panel=Stack(16,Columns("64,*,Auto",GameIcon(info,50),Stack(4,DisplayText(TitleOf(vm.Selected),28),Code(info.Filename)),vm.Selected.WorkingBytes==null?State("Checksum valid"):Explain(State("Working save · verified"),HelpTopic.Working)),
            Rule(),Columns("1.2*,*,*",trainer,Alola(a)?Stack(8,Stamp("Alola"),Txt($"{pc.Length} in PC",20,bold:true)):gym,dex),Rule(),
            Columns("*,Auto",Section("Party",$"{party.Length} / 6"),
                Command("Scan legality",()=>BankAction(()=>ShowLegality(vm.Selected!,Reveal)))),Slots(party,InspectSlot,buttons),
            Section("PC storage",$"{pc.Length} Pokémon  ·  Active box {a.ActiveBox}"));
        if(pc.Length==0)panel.Children.Add(Txt("PC storage is empty.",14,P.Soft));
        foreach(var group in pc.GroupBy(x=>x.Box))
            panel.Children.Add(boxes[group.Key]=new Expander { Header=$"Box {group.Key:D2}    ·    {group.Count()} Pokémon",Content=Slots(group,InspectSlot,buttons),IsExpanded=group.Key==a.ActiveBox,HorizontalAlignment=HorizontalAlignment.Stretch });
        panel.Children.Add(Rule());
        panel.Children.Add(Section("Progress"));
        var metrics=vm.Metrics;
        foreach(var line in metrics.SkipLast(1))panel.Children.Add(Txt(line));
        if(a.Format=="gb-rb")panel.Children.Add(new Expander { Header="Raw event flags",Content=Code(metrics[^1]) });
        else panel.Children.Add(Txt(metrics[^1],14,P.Soft));
        panel.Children.Add(Rule());
        panel.Children.Add(Columns("*,Auto",Explain(Txt("Original save",17,bold:true),HelpTopic.Original),Caption($"{vm.Selected.Bytes.Length / 1024.0:0.##} KiB")));
        foreach(var receipt in info.LinkHistory??[])
            panel.Children.Add(Caption($"Dexarium Link · {receipt.TitleName} {receipt.TitleId} · {receipt.BackupName} · {receipt.Received.ToLocalTime():g}"));
        var titles=vm.TitleOptions.ToArray();
        if(titles.Count(t=>t!=null)>1)
        {
            panel.Children.Add(Txt(info.Format.StartsWith("gba-") || info.Format.StartsWith("ds-")?"Shared save layout · choose the game if known.":"Game label · "+SaveTitles.Family(info.Format)+" save structure.",14,P.Soft));
            panel.Children.Add(Row(8,titles.Select(t=>Command(t??"Unspecified",()=>vm.Run(()=>vm.Label(t),"Archive label saved."),selected:t==info.Game)).ToArray()));
        }
        if(info.Aliases is {Length:>0})panel.Children.Add(Txt("Also known as · "+string.Join(", ",info.Aliases)));
        panel.Children.Add(Explain(Code("SHA-256   "+info.Hash),HelpTopic.Hash));
        panel.Children.Add(Row(Small,Command("Remove save…",()=>BankAction(()=>RemoveSave(info))),
            Command("Delete permanently…",()=>BankAction(()=>DeleteSave(info)))));
        if(!compact)
        {
            inspector.Content=Box(Stack(12,Stamp("Inspector",P.Accent),Rule(),
                Txt("Select a Pokémon in your party or a PC box to see its details.",14,P.Soft)),12,P.Surface,true);
            if(locating.Source is {} target)Reveal(target);
            return Columns("*,280",Scroll(panel),inspector);
        }
        inspector.IsVisible=false;
        page.Children.Add(Scroll(panel));
        page.Children.Add(inspector);
        if(locating.Source is {} source)Reveal(source);
        return page;
    }
}
