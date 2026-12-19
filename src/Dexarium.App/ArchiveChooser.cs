using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell
{
    readonly RecentArchives recentArchives;
    string? recentArchive;

    void TrackOpenedArchive()
    {
        if(recentArchive==vm.PathName)return;
        recentArchive=vm.PathName;
        if(recentArchive!=null)recentArchives.Remember(recentArchive);
    }

    Control ArchiveChooser()
    {
        var entries=recentArchives.Load();
        var content=Stack(20,Row(12,Mark("logo",P.Text,36),DisplayText("Dexarium",36)),
            Txt("Open your collection",24,bold:true),
            Txt("Choose a .dexarium archive or create a new one.",15,P.Soft),
            Row(12,Command("Open archive",()=>Pick("Open"),"folder",true),
                Command("Create archive",()=>Pick("New"),"plus")));
        if(vm.Status.Length>0 && vm.Status!="Create or open a collection to begin.")
            content.Children.Add(Box(Txt(vm.Status,14,P.Accent),12,P.Surface));
        content.Children.Add(Rule());
        content.Children.Add(Txt("Recent archives",18,bold:true));
        if(entries.Length==0)content.Children.Add(Txt("Your recently opened archives will appear here.",14,P.Soft));
        foreach(string path in entries){
            var filename=Txt(Path.GetFileNameWithoutExtension(path),17,bold:true);
            var location=Txt(path,12,P.Soft);
            location.TextTrimming=TextTrimming.CharacterEllipsis;
            var open=Press(Columns("32,*",Mark("archive"),Stack(4,filename,location)),
                "Open "+Path.GetFileName(path),()=>vm.Run(()=>vm.Open(path,false),"Verified and loaded."));
            ToolTip.SetTip(open,path);
            content.Children.Add(open);
        }
        if(recentArchives.Error is {} error)content.Children.Add(Txt(error,13,P.Accent));
        content.Children.Add(Txt("You can also drop a .dexarium archive into this window.",13,P.Soft));
        return new Border{
            Background=Ink(P.Ground),
            Child=Scroll(new Border{MaxWidth=640,Padding=new Thickness(24,40),
                HorizontalAlignment=HorizontalAlignment.Center,Child=content})
        };
    }
}
