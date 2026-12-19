using Dexarium.Presentation;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Dexarium.Domain;
using System.Numerics;
namespace Dexarium.App;

public sealed partial class Shell
{
    int MarginSize=>compact?16:28;
    string ArchiveName=>Path.GetFileNameWithoutExtension(vm.PathName)??"Dexarium";
    string TitleOf(Original save)=>"Pokémon "+save.Info.Display();
    Control Sidebar()
    {
        var logo=Row(Small,Mark("logo",P.Text,30),DisplayText("Dexarium",compact?24:30));
        var bar=Stack(Tiny,Box(logo,8),Box(Stamp("Workspace"),8));
        foreach(string page in Pages.Where(x=>x!="Settings" && (x!="Devices" || vm.DevicesAvailable)))
        {
            bool current=page==vm.Page || (page=="Saves" && vm.Page=="Analyzer");
            var ink=current?P.Accent:P.Soft;
            var b=Press(Row(12,Mark(page,ink),Txt(page,14,current?P.Text:P.Soft,true)),page,()=>Go(page),current);
            ToolTip.SetTip(b,page+"   ⌘"+(Array.IndexOf(Pages,page)+1));
            bar.Children.Add(b);
        }
        var archive=Stack(Small,Rule(),Box(Stamp("Archive"),8),
            Press(Row(12,Mark("plus"),Txt("New",14)),"New archive",()=>Pick("New")),
            Press(Row(12,Mark("folder"),Txt("Open",14)),"Open archive",()=>Pick("Open")));
        if(vm.PathName!=null) archive.Children.Add(Press(Row(12,Mark("archive"),Txt("Close",14)),"Close archive",()=>vm.Run(vm.Close)));
        var bottom=Stack(Small,Rule(),Press(Row(12,Mark("Settings"),Txt("Settings")),"Settings",()=>Go("Settings"),vm.Page=="Settings"));
        DockPanel.SetDock(bottom,Dock.Bottom);
        var wrap=new DockPanel{Children={bottom,Scroll(Stack(24,bar,archive))}};
        return new Border { Background=Ink(P.Rail),BorderBrush=Ink(P.Line),BorderThickness=new Thickness(0,0,1,0),
            Padding=new Thickness(compact?8:12,16),Child=wrap };
    }
    Control Toolbar()
    {
        var commands=Row(Small);
        if(vm.PathName!=null)
        {
            if(vm.Page=="Bank" && vm.Bank.Enabled)
            {
                if(vm.Bank.Box!=null)
                {
                    commands.Children.Add(Command("From save",()=>BankAction(ImportSave),"Saves"));
                    commands.Children.Add(Command("Import Pokémon",()=>BankAction(ImportFiles),"import",true));
                }
                commands.Children.Add(Command("New box",()=>BankAction(NewBox),"plus"));
            }
            else if(vm.Page=="Analyzer" && vm.Selected!=null)
            {
                if(vm.Selected.WorkingBytes!=null)
                    commands.Children.Add(Command("Export working",()=>Pick("Working"),"export",true));
                commands.Children.Add(Command("Export original",()=>Pick("Export"),"export",vm.Selected.WorkingBytes==null));
            }
            else if(vm.Page is not ("Settings" or "Devices"))
            {
                if(vm.Page=="Saves" && vm.Bank.Enabled && vm.Saves.Length>=2)
                    commands.Children.Add(Command("Trade",()=>BankAction(TradeDialog)));
                if(vm.Page=="Saves" && vm.Retained.Length>0)
                    commands.Children.Add(Command("Recover saves…",()=>BankAction(RecoverSave)));
                commands.Children.Add(Command("Import save",()=>Pick("Import"),"import",true));
            }
        }
        var crumb=vm.PathName==null?Txt("Local workspace",14,P.Text,true):Code(Path.GetFileName(vm.PathName),P.Text);
        crumb.TextWrapping=TextWrapping.NoWrap;crumb.TextTrimming=TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(crumb,vm.PathName??"No archive open");
        Control left=vm.Page=="Analyzer"?Command("All saves",()=>Go("Saves"),"back"):Mark("archive",P.Accent);
        return new Border { BorderBrush=Ink(P.Line), BorderThickness=new Thickness(0,0,0,1),
            Padding=new Thickness(MarginSize,12),Child=Columns("Auto,12,*,Auto",left,new Border(),crumb,commands)};
    }

    void Draw()
    {
        MaintainLinkArchive();
        search=null;
        TrackOpenedArchive();
        if(vm.PathName==null){
            Title="Dexarium";
            Content=ArchiveChooser();
            return;
        }
        Title=vm.PathName==null?"Dexarium":ArchiveName+" — Dexarium";
        var status=Stack(Small,Toolbar());
        if(vm.Status.Length>0 && vm.Status!="Create or open a collection to begin.")
            status.Children.Add(Box(Txt(vm.Status,14,vm.Status.StartsWith("Could")?P.Accent:P.Text),12,P.Surface));
        Control page = vm.Page switch
        {
            "Settings"=>Scroll(Settings()),
            "Devices" when vm.DevicesAvailable=>Scroll(Devices()),
            _ when vm.PathName==null=>Scroll(Welcome()),
            "Bank"=>BankPage(),
            "Dashboard"=>Scroll(Overview()),
            "Saves"=>LibraryView(),
            "Analyzer" when vm.Selected!=null=>Analyzer(),
            "Pokédex"=>collectionMode==3 && vm.Selected!=null?Dex():CollectionDex(),
            _=>Scroll(EmptyLibrary())
        };
        var inset=new Border{Padding=new Thickness(MarginSize,20,MarginSize,16),Child=page};
        var root=Columns(compact?"168,*":"208,*",Sidebar(),Above(status,inset));
        root.Background=Ink(P.Ground);
        Content=root;
    }
    Control Settings()=>Stack(Gap,DisplayText("Settings"),Rule(),
        Section("Appearance"),Row(Small,Command("Dark",()=>vm.Run(()=>ChangeTheme(false)),selected:!light),
            Command("Light",()=>vm.Run(()=>ChangeTheme(true)),selected:light)),
        Section("Default Saves view"),
        Row(Small,DefaultViewButton(SaveView.Atlas),DefaultViewButton(SaveView.List),DefaultViewButton(SaveView.Grid)),
        Rule(),Section("Sprite catalog"),Txt(pack),Txt("Install a permitted pixel-art pack in ~/.dexarium/sprites and restart Dexarium.",14,P.Soft),
        Rule(),Section("Preservation"),Txt("Original saves are read-only. Archive updates are automatic and verified with SHA-256.",14,P.Soft),
        vm.Bank.Enabled?Command("Clean up legacy backups…",()=>BankAction(CleanupBackups)):new Border(),
        Rule(),Section("Keyboard shortcuts"),Pair("Dashboard · Saves · Pokédex · Settings","⌘1 – ⌘4"),Pair("Pokémon Bank","⌘5"),Pair("New · Open","⌘N · ⌘O"),
        Pair("Import · Export original","⌘I · ⌘E"),Pair("Search this view","⌘F"));

    Control Welcome()=>Stack(24,new Landscape(184),Stamp("Personal collection archive",P.Accent),
        DisplayText("Welcome to Dexarium",34),Txt("Preserve original saves and explore your collection offline.",16,P.Soft),
        Row(Small,Command("Create archive",()=>Pick("New"),"plus",true),Command("Open archive",()=>Pick("Open"),"folder")),
        Rule(),Txt("You can also drop a .dexarium archive into this window.",14,P.Soft));

    Control EmptyLibrary()=>Stack(Gap,Stamp(vm.Page,P.Accent),Txt("No saves yet",24,bold:true),
        Txt("Import or drop an international Generation I–VII save to begin.",15,P.Soft));

    Control Overview()
    {
        var all=vm.Saves.SelectMany(s=>vm.Details(s).Pokemon).ToArray();
        Control Stat(int n,string label)=>Stack(Tiny,DisplayText(n.ToString(),30),Txt(label,13,P.Soft));
        var games=Stack(Small,Section("Save library",vm.Saves.Length+" records"),Rule());
        foreach(var save in vm.Saves.Take(4))
        {
            var a=vm.Details(save);
            games.Children.Add(Press(Columns("52,*,Auto,32",GameIcon(save.Info,40),
                Stack(4,DisplayText(TitleOf(save),20),Caption(a.Trainer+"  /  "+a.PlayTime)),
                Caption(a.Pokemon.Length+" Pokémon"),Mark("right")),TitleOf(save)+" "+a.Trainer,()=>vm.Run(()=>vm.Inspect(save))));
        }
        if(vm.Saves.Length==0)games.Children.Add(Txt("Drop a Game Boy, GBA, DS or decrypted 3DS main save here to begin.",14,P.Soft));
        else
        {
            var open=Command("View all saves",()=>Go("Saves"),"right");
            open.HorizontalAlignment=HorizontalAlignment.Left;
            games.Children.Add(open);
        }
        var log=Stack(12,Section("Recent activity","Session"),Rule());
        foreach(var item in vm.Activity.Take(4))
            log.Children.Add(Columns("64,*",Caption(item.Time),Txt(item.Action)));
        var checks=Stack(12,Section("Preservation"),Rule(),State("Inventory verified"),Pair("Recovery",vm.Recovery),Columns("*,Auto",Explain(Txt("Originals",14,P.Soft),HelpTopic.Original),Caption("Read-only")));
        return Stack(Gap,Columns("*,Auto",DisplayText(ArchiveName),Stamp("Archive overview",P.Accent)),
            new Landscape(compact?140:160),
            Columns("*,*,*,*",Stat(vm.Saves.Length,"Save files"),Stat(all.Length,"Pokémon"),
                Stat(all.Select(x=>x.Species).Distinct().Count(),"Unique species"),Explain(Stat(all.Count(x=>x.Shiny),"Shiny DVs"),HelpTopic.Shiny)),
            Rule(),compact?Stack(24,games,Columns("*,24,*",checks,new Border(),log)):Columns("1.6*,32,*",games,new Border(),Stack(24,checks,log)));
    }
}
