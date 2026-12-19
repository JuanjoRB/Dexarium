using Avalonia.Controls;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell
{
    async Task TransferDialog(BankEntry member,bool returning)
    {
        var origin=member.Rep.Source?.SaveId;
        var saves=vm.Saves.Where(s=>(s.Info.Id==origin)==returning).ToArray();
        if(saves.Length==0)throw new InvalidOperationException(returning?"No origin save.":"Import another supported save first.");
        var game=Options("Destination save",saves.Select(s=>$"{s.Info.Display()} · {s.Info.Trainer} · {s.Info.Filename}").ToArray());
        var slot=Options("Storage",[],-1);
        var vc=Options("Confirm Virtual Console source language",["Choose only for a Virtual Console save","English","French","Italian","German","Spanish"]);
        int?[] languages=[null,2,3,4,5,7];
        var consoleSource=Stack(4,Txt("I confirm this is a Virtual Console save in the selected language"),vc);
        consoleSource.IsVisible=false;
        var feedback=new ContentControl();
        var capacity=Txt("");
        Button? confirm=null;
        TransferPreview? plan=null;
        StorageTarget[] targets=[];
        void Refresh()
        {
            plan=null;
            if(confirm!=null)confirm.IsEnabled=false;
            if(game.SelectedIndex<0 || slot.SelectedIndex<0 || slot.SelectedIndex>=targets.Length)return;
            var save=saves[game.SelectedIndex];
            var target=targets[slot.SelectedIndex];
            consoleSource.IsVisible=member.Rep.Format.Generation is 1 or 2 && save.Info.Format.StartsWith("3ds7-");
            plan=Bank.PreviewTransfer(save.Info.Id,target.Box,returning,consoleSource.IsVisible && vc.SelectedIndex>0?languages[vc.SelectedIndex]:null);
            var result=Stack(8,Stamp(plan.Compatible?"Compatible":"Unavailable",plan.Compatible?P.Good:P.Accent));
            result.Children.Add(Txt($"{save.Info.Display()} · Gen {plan.Generation} · {target.Name}",16,bold:true));
            if(plan.Compatible)
            {
                result.Children.Add(Txt($"Next empty slot {target.FirstFree??target.Used+1} · {plan.Warning}"));
                result.Children.Add(Txt("Leaves the Bank after verification. Export working in the Analyzer to use this save.",14,P.Soft));
            }
            else result.Children.Add(Txt(plan.Blocked!,14,P.Accent));
            feedback.Content=result;
            if(confirm!=null)confirm.IsEnabled=plan.Compatible;
        }
        void Choose()
        {
            if(game.SelectedIndex<0)return;
            targets=Bank.Targets(saves[game.SelectedIndex].Info.Id);
            slot.ItemsSource=targets.Select(t=>$"{t.Name} · {t.Free} free of {t.Capacity}").ToArray();
            capacity.Text=$"Free slots · party {targets.Where(t=>t.Box==0).Sum(t=>t.Free)} · PC {targets.Where(t=>t.Box>0).Sum(t=>t.Free)}";
            int preferred=Array.FindIndex(targets,t=>t.Box>0 && t.Free>0);
            slot.SelectedIndex=Math.Max(0,preferred);
            Refresh();
        }
        vc.SelectionChanged+=(_,_)=>Refresh();
        Choose();
        game.SelectionChanged+=(_,_)=>Choose();
        slot.SelectionChanged+=(_,_)=>Refresh();
        int.TryParse(member.A.Species,out int species);
        var summary=Columns("100,*",SpriteImage(species,member.Species,member.A.Form,member.A.Shiny==true,96,member.A.Gender),
            Stack(5,Txt(member.Heading,18,bold:true),Txt(member.Summary,14,P.Focus),
                Txt("From "+(member.Game=="Unknown"?"Bank":member.Game)+" · "+member.Box.Name,14,P.Soft)));
        var pane=Stack(10,summary,Rule(),Txt("Destination save"),game,consoleSource,capacity,slot,feedback);
        if(!await Ask(returning?"Return to origin":"Transfer to save",pane,returning?"Return":"Transfer",584,
            b=>{confirm=b;b.IsEnabled=plan?.Compatible==true;}) || plan==null)return;
        Bank.Transfer(plan);
        vm.BankChanged($"Transferred {member.Species} to {saves[game.SelectedIndex].Info.Display()} · {plan.Target.Name}");
    }
}
