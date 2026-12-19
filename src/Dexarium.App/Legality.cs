using Dexarium.Presentation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Dexarium.Domain;

namespace Dexarium.App;

public sealed partial class Shell
{
    string StatusColor(LegalityStatus status)=>status switch {
        LegalityStatus.Legal=>P.Good,LegalityStatus.Fishy=>P.Warning,
        LegalityStatus.Illegal=>P.Error,_=>P.Info
    };

    Control LegalityDetails(LegalityResult result)
    {
        var tone=result.Status switch {LegalityStatus.Legal=>UiTone.Success,LegalityStatus.Fishy=>UiTone.Attention,
            LegalityStatus.Illegal=>UiTone.Error,_=>UiTone.Information};
        var panel=Stack(12,Explain(Txt("Legality",16,bold:true),HelpTopic.Legality),ReadableUi.Status(VisualTheme,tone,result.Status.Label()));
        if(result.Status==LegalityStatus.Fishy)
            panel.Children.Add(Txt(LegalityText.Note,13,P.Soft));
        foreach(var issue in result.Issues)
        {
            bool note=issue.Status==LegalityStatus.Fishy;
            var text=issue.Explanation();
            if(note && result.Status==LegalityStatus.Illegal)text="Separate note · "+text;
            panel.Children.Add(ReadableUi.Card(VisualTheme,note?"Note to review":"Check result",Txt(text,14,note?P.Warning:StatusColor(issue.Status))));
        }
        return Box(panel,8,P.Rail);
    }

    async Task ShowLegality(Original save,Action<SourceSlot> select)
    {
        var dialog=new Window {
            Width=610,Height=600,MinWidth=420,MinHeight=300,Title="Legality report",
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Ink(P.Ground),RequestedThemeVariant=RequestedThemeVariant
        };
        var summary=Txt("Checking party and PC…",14,P.Soft);
        var rows=Stack(6);
        var top=Stack(8,Columns("*,Auto",Explain(Txt("Legality report",20,bold:true),HelpTopic.Legality),Command("Close",()=>dialog.Close())),
            Code(save.Info.Filename),summary,Rule());
        dialog.Content=Box(Above(top,Scroll(rows)),16);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)dialog.Close();};
        var closed=dialog.ShowDialog<SourceSlot?>(this);
        try
        {
            var entries=await Task.Run(()=>vm.ScanLegality(save));
            if(closed.IsCompleted)return;
            summary.Text=string.Join("   ·   ",entries.GroupBy(e=>e.Result.Status).Select(g=>$"{g.Count()} {g.Key.Label()}"));
            if(entries.Any(e=>e.Result.Status==LegalityStatus.Fishy))
                top.Children.Insert(2,Txt(LegalityText.Note,13,P.Soft));
            foreach(var entry in entries)
            {
                var m=entry.Member;
                var result=entry.Result;
                var location=SourceName(entry.Location);
                var status=result.Status.Label();
                var sprite=SpriteImage(m.Species,m.Name,m.Form,m.Shiny,56,m.Observations?.Gender);
                var name=string.IsNullOrWhiteSpace(m.Nickname)||m.Name.Equals(m.Nickname,StringComparison.OrdinalIgnoreCase)
                    ?m.Name:$"{m.Nickname} · {m.Name}";
                var line=Stack(3,Columns("*,Auto",Txt(name,15,bold:true),Txt(status,14,StatusColor(result.Status),true)),
                    Txt(location,13,P.Soft));
                if(result.Issues.Count>0)line.Children.Add(Txt(result.Summary(),13));
                rows.Children.Add(Press(Columns("72,*",sprite,line),$"{name}, {location}, {status}",
                    ()=>dialog.Close(entry.Location),framed:true));
            }
            if(await closed is {} selected && vm.Selected==save)select(selected);
        }
        finally { if(!closed.IsCompleted)dialog.Close(); }
    }
}
