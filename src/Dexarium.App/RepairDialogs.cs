using Avalonia.Controls;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell
{
    async Task ReviewFix(BankEntry item)
    {
        if(Bank.Legality(item) is {Status:LegalityStatus.Unavailable} unavailable)
        {
            vm.Run(()=>{},"Fixes unavailable · "+unavailable.FirstIssue);
            return;
        }
        bool crystal=item.Rep.Format.Generation is 3 or 4 or 5 or 6 or 7 || item.Rep.Format.Id is "gb2-int-party" or "gb2-int-box";
        var operations=new List<(Repair Kind,string Label)> { (Repair.Moves,"Suggest moves") };
        if(crystal)operations.Add((Repair.Met,"Correct met location and level"));
        operations.Add((Repair.Preserve,"Auto-legalize · preserve first"));
        var picker=Options("Operation",operations.Select(x=>x.Label).ToArray());
        var summary=Txt("",14);
        void Describe()=>summary.Text=operations[picker.SelectedIndex].Kind switch {
            Repair.Moves=>"Suggest a replacement moveset. Review each move and its PP before accepting.",
            Repair.Met=>"Uses Generation III–VII or existing Crystal encounter data. A suggested encounter may raise the current level and refresh party stats.",
            _=>"Try encounter and move corrections on a copy. Any available rebuild requires separate approval."
        };
        Describe();
        picker.SelectionChanged+=(_,_)=>{if(picker.SelectedIndex>=0)Describe();};
        var heading=Columns("88,*",SpriteImage(int.Parse(item.A.Species!),item.Species,item.A.Form,item.A.Shiny==true,80,item.A.Gender),
            Stack(4,Txt(item.Heading,18,bold:true),Txt(item.Origin,14,P.Soft)));
        var pane=Stack(12,heading,picker,summary,Rule(),
            Txt("Relearn moves, Poké Ball, ribbon and trash-byte fixes are unavailable.",13,P.Soft));
        if(!crystal)pane.Children.Add(Txt("Generation I stores no met location or level.",13,P.Soft));
        pane.Children.Add(Txt("Only the selected Bank entry can change. A legal result cannot prove how it was acquired.",14,P.Soft));
        if(!await Ask("Legality fixes",pane,"Preview",480))return;
        var operation=operations[picker.SelectedIndex];
        var preview=Bank.PreviewFix(item.Id,operation.Kind);
        while(true)
        {
            var outcome=preview.Outcome switch {
                RepairOutcome.Partial when preview.After.Status==LegalityStatus.Fishy=>"Passed with a note",
                RepairOutcome.Partial=>"Partial success",RepairOutcome.NoChanges=>"No changes",
                _=>preview.Outcome.ToString()
            };
            var title=preview.Operation==Repair.Rebuild?"Encounter rebuild":operation.Label;
            var body=Stack(10,Txt(item.Heading,18,bold:true),Txt(title,14,P.Soft),
                Txt($"{outcome} · {preview.Before.Status.Label()} → {preview.After.Status.Label()}",16,StatusColor(preview.After.Status),true),
                Txt(preview.Message));
            if(preview.CanAccept)
            {
                body.Children.Add(Rule());
                foreach(var change in preview.Changes)
                    body.Children.Add(ReadableUi.Comparison(VisualTheme,change.Field,change.Before,change.After,
                        "Proposed by the selected operation; nothing changes until you accept.","Earlier version remains available","Before","Proposed result"));
                body.Children.Add(Rule());
                body.Children.Add(Txt("Accepting adds a new Bank version. Earlier versions and saves stay intact.",14,P.Soft));
            }
            if(preview.After.Issues.Count>0)body.Children.Add(LegalityDetails(preview.After));
            if(!preview.CanAccept && !preview.CanRebuild)
            {
                vm.Run(()=>{},outcome+" · "+preview.Message);
                return;
            }
            ComboBox? next=null;
            if(preview.CanAccept && preview.CanRebuild)
            {
                next=Options("Next step",["Accept this partial fix","Explore a separate rebuild"]);
                body.Children.Add(next);
            }
            var label=next!=null?"Continue":preview.CanAccept?"Accept changes":"Explore rebuild…";
            if(!await Ask("Review changes",body,label,560,cancel:"Discard"))return;
            if(preview.CanAccept && next?.SelectedIndex!=1)
            {
                if(next!=null && !await Ask("Accept partial fix?",Txt("Some checks still fail. Save this exact preview as a new Bank version?"),"Accept changes",280))return;
                var status=Bank.AcceptFix(preview);
                vm.BankChanged($"{item.Heading} · {title} · {status.Status.Label()}");
                return;
            }
            var warning=Stack(12,Txt("This creates a different encounter for the same species.",16,bold:true),
                Txt("Trainer, nickname, level, moves, shiny status, DVs, training, item and caught data may change. This cannot establish legitimate acquisition."),
                Txt("You will review the exact changes before anything is saved.",14,P.Soft));
            if(!await Ask("Preview a destructive rebuild?",warning,"Generate rebuild preview",360))return;
            preview=Bank.PreviewRebuild(preview,true);
        }
    }
}
