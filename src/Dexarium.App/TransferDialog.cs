using Avalonia.Controls;
using Avalonia.Automation;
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
        var mode=Options("Transfer mode",["Existing transfer rules","Universal Transfer · custom conversion"]);
        var consent=new CheckBox {Content=Txt(UniversalText.Consent,14),IsVisible=false};
        AutomationProperties.SetName(consent,UniversalText.Consent);
        var decisions=new Dictionary<string,string>(StringComparer.Ordinal);
        var vc=Options("Confirm Virtual Console source language",["Choose only for a Virtual Console save","English","French","Italian","German","Spanish"]);
        int?[] languages=[null,2,3,4,5,7];
        var consoleSource=Stack(4,Txt("I confirm this is a Virtual Console save in the selected language"),vc);
        consoleSource.IsVisible=false;
        var feedback=new ContentControl();
        var capacity=Txt("");
        Button? confirm=null;
        TransferPreview? plan=null;
        StorageTarget[] targets=[];
        void UpdateConfirmation(){if(confirm!=null)confirm.IsEnabled=plan!=null && UniversalText.CanConfirm(plan,consent.IsChecked==true);}
        void Refresh()
        {
            plan=null;
            consent.IsChecked=false;
            consent.IsVisible=mode.SelectedIndex==1;
            if(confirm!=null)confirm.IsEnabled=false;
            if(game.SelectedIndex<0 || slot.SelectedIndex<0 || slot.SelectedIndex>=targets.Length)return;
            var save=saves[game.SelectedIndex];
            var target=targets[slot.SelectedIndex];
            consoleSource.IsVisible=mode.SelectedIndex==0 && member.Rep.Format.Generation is 1 or 2 && save.Info.Format.StartsWith("3ds7-");
            plan=Bank.PreviewTransfer(save.Info.Id,target.Box,returning,consoleSource.IsVisible && vc.SelectedIndex>0?languages[vc.SelectedIndex]:null,
                universal:mode.SelectedIndex==1,universalDecisions:decisions);
            var result=Stack(8,Stamp(plan.Compatible?"Compatible":plan.Moves.Any(m=>!m.Resolved)?"Move choices needed":"Unavailable",plan.Compatible?P.Good:P.Accent));
            result.Children.Add(Txt($"{save.Info.Display()} · Gen {plan.Generation} · {target.Name}",16,bold:true));
            if(plan.Universal && plan.Plan is {} unified){
                result.Children.Add(Txt("Compatibility review",18,bold:true));
                result.Children.Add(Txt("Everything we can evaluate is listed together. Some details can be preserved in Dexarium while the destination uses a compatible copy. Choices below never edit your original Pokémon or imported saves. Transfer stays disabled until the whole destination record passes verification and you give final consent.",14));
                foreach(var issue in unified.Issues.Where(i=>!i.Key.StartsWith("move.",StringComparison.Ordinal) && !i.Key.StartsWith("restore.",StringComparison.Ordinal))){
                    result.Children.Add(Txt(issue.Title+" · "+(issue.Kind==CompatibilityKind.Impossible?"Cannot transfer":issue.Kind==CompatibilityKind.Choice&&!issue.Resolved?"Your choice needed":"Safely adaptable"),15,
                        issue.Kind==CompatibilityKind.Impossible?P.Accent:P.Focus,bold:true));
                    result.Children.Add(Txt(issue.Explanation,14));
                    if(issue.Before!=null || issue.After!=null)result.Children.Add(Txt($"Before: {issue.Before} → Destination: {issue.After}",14,P.Soft));
                }
                if(unified.Item is {} item){
                    result.Children.Add(new Expander {Header="Item custody and Bag option",Content=Stack(6,
                        Txt(item.Bag.Reason,14),Txt("Attached means one item is with this Pokémon. Metadata-only means its value is recoverable from this archive, with no Bag item created. Unknown or externally deposited custody is historical evidence only and will never be automatically recreated.",14),
                        Txt("Bag deposit unavailable",14,P.Soft),
                        Txt(string.Join("\n",item.Custody.Select(c=>$"{c.Name} · "+(c.State switch {"MetadataOnly"=>"Preserved in Dexarium only","BagDeposited"=>"In an external Bag","Unknown"=>"Current custody unknown",_=>"Attached in destination"}))),14,P.Soft))});
                }
            }
            if(plan.Compatible)
            {
                result.Children.Add(Txt($"Next empty slot {target.FirstFree??target.Used+1}"));
                foreach(var paragraph in plan.Universal?UniversalText.Paragraphs(plan.Warning):[plan.Warning])
                    result.Children.Add(Txt(paragraph));
                result.Children.Add(Txt("Leaves the Bank after verification. Export working in the Analyzer to use this save.",14,P.Soft));
                if(plan.Universal){
                    var comparisons=Stack(6);
                    foreach(var field in plan.Changes.Where(f=>!f.Key.StartsWith("raw.",StringComparison.Ordinal)))
                        comparisons.Children.Add(Txt(UniversalText.Comparison(field),13,P.Soft));
                    result.Children.Add(new Expander{Header="Detailed before and after values",Content=comparisons});
                }
            }
            else if(plan.Plan==null)result.Children.Add(Txt(plan.Blocked!,14,P.Accent));
            foreach(var decision in plan.Decisions){
                result.Children.Add(Txt(UniversalText.Label(decision.Key),15,bold:true));
                result.Children.Add(Txt($"Earlier: {UniversalText.Value(decision.Earlier)}. Your later edit, mapped to this game's format: {UniversalText.Value(decision.Current)}.",14));
                var choice=Options("Choose a value for "+UniversalText.Label(decision.Key),
                    ["Choose before continuing","Keep my later edit","Restore the earlier value; remember my edit in Dexarium"],
                    decisions.GetValueOrDefault(decision.Key) switch {"current"=>1,"earlier"=>2,_=>0});
                choice.SelectionChanged+=(_,_)=>{
                    if(decision.Key.StartsWith("Move",StringComparison.Ordinal) || decision.Key=="EXP")
                        foreach(var key in decisions.Keys.Where(k=>k.StartsWith("move.",StringComparison.Ordinal)).ToArray())decisions.Remove(key);
                    if(choice.SelectedIndex==0)decisions.Remove(decision.Key);
                    else decisions[decision.Key]=choice.SelectedIndex==1?"current":"earlier";
                    Refresh();
                };
                result.Children.Add(choice);
            }
            if(plan.Universal && plan.Moves.Length>0){
                result.Children.Add(Rule());
                result.Children.Add(Txt("Moves · before and after",18,bold:true));
                result.Children.Add(Txt("An older game may not have a move, or this Pokémon may learn it differently there. Choose each replacement yourself, or try suggestions and review them. Nothing changes until you approve the whole transfer.",14));
                result.Children.Add(Txt("Suggested replacements use this game's learning data at the current level. A TM/HM or tutor may still need to be obtained in your game. They do not prove a legitimate encounter.",14,P.Soft));
                if(plan.Moves.Any(m=>!m.Resolved))result.Children.Add(Command("Suggest available replacements",()=>{
                    var suggestions=UniversalText.SuggestMoves(plan.Moves,decisions);
                    foreach(var entry in suggestions)decisions[entry.Key]=entry.Value;
                    Refresh();
                }));
                foreach(var move in plan.Moves){
                    result.Children.Add(Txt(UniversalText.MoveSummary(move),16,move.Resolved?P.Good:P.Accent,bold:true));
                    if(move.State==UniversalMoveState.Compatible && move.Choice==null)continue;
                    result.Children.Add(Txt(move.Reason,14));
                    if(move.Candidates.Length==0)result.Children.Add(Txt("No ordinary replacement is available with the other selected moves. You can explicitly leave this slot empty if another usable move remains, or cancel.",14,P.Accent));
                    var labels=new List<string>{"Choose before continuing"};
                    var values=new List<string?>{null};
                    foreach(var candidate in move.Candidates){
                        labels.Add($"{candidate.Name} · {candidate.Type} · {candidate.Method}");
                        values.Add(candidate.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    }
                    if(move.State==UniversalMoveState.HistoryRequired){labels.Add("Keep "+move.Name+" · I accept that its learning history is unverified");values.Add("history");}
                    labels.Add("Leave this slot empty · remember the original in Dexarium");values.Add("0");
                    var picker=Options("Resolution for move "+move.Slot+" · "+move.Name,labels.ToArray(),Math.Max(0,values.IndexOf(move.Choice)));
                    picker.SelectionChanged+=(_,_)=>{
                        var selected=values.ElementAtOrDefault(picker.SelectedIndex);
                        if(selected==null)decisions.Remove(move.Key);else decisions[move.Key]=selected;
                        Refresh();
                        // Refresh reconstructs the preview. Return keyboard focus
                        // to the same named selector so arrow/tab navigation works.
                        Avalonia.Threading.Dispatcher.UIThread.Post(()=>{
                            if(feedback.Content is Control content)
                                Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(content).OfType<ComboBox>()
                                    .FirstOrDefault(c=>AutomationProperties.GetName(c)==AutomationProperties.GetName(picker))?.Focus();
                        });
                    };
                    result.Children.Add(picker);
                    result.Children.Add(new Expander {Header="Learning and restoration details",Content=Txt(
                        $"Original: {move.Name}, {move.PP} remaining PP, {move.PPUps} PP Ups. "+
                        "Replacing a move gives it full base PP and no PP Ups; its earlier use counts stay preserved. Explicitly emptying a slot shifts remaining moves up with their use counts. "+
                        "Move choices here take priority over earlier move-field restoration choices. Original moves, relearn moves and encounter details stay in immutable archive representations. "+
                        "An unchanged return restores remembered moves. Later edits require your choices. An exported Pokémon file alone cannot restore that history.",14)});
                }
            }
            feedback.Content=result;
            UpdateConfirmation();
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
        mode.SelectionChanged+=(_,_)=>{decisions.Clear();Refresh();};
        consent.IsCheckedChanged+=(_,_)=>UpdateConfirmation();
        Choose();
        game.SelectionChanged+=(_,_)=>{decisions.Clear();Choose();};
        slot.SelectionChanged+=(_,_)=>Refresh();
        int.TryParse(member.A.Species,out int species);
        var summary=Columns("100,*",SpriteImage(species,member.Species,member.A.Form,member.A.Shiny==true,96,member.A.Gender),
            Stack(5,Txt(member.Heading,18,bold:true),Txt(member.Summary,14,P.Focus),
                Txt("From "+(member.Game=="Unknown"?"Bank":member.Game)+" · "+member.Box.Name,14,P.Soft)));
        var pane=Stack(10,summary,Rule(),Explain(Txt("Transfer mode"),HelpTopic.UniversalTransfer),mode,Txt("Destination save"),game,consoleSource,capacity,slot,feedback,consent);
        if(!await Ask(returning?"Return to origin":"Transfer to save",pane,returning?"Return":"Transfer",584,
            b=>{confirm=b;UpdateConfirmation();}) || plan==null)return;
        Bank.Transfer(plan,acceptUniversal:plan.Universal && consent.IsChecked==true);
        vm.BankChanged($"Transferred {member.Species} to {saves[game.SelectedIndex].Info.Display()} · {plan.Target.Name}");
    }
}
