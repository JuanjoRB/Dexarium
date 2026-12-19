using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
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
        int selectedGame=0,selectedStorage=0,selectedMode=0,selectedLanguage=0;
        int?[] languages=[null,2,3,4,5,7];
        StorageTarget[] targets=[];
        TransferWizard? wizard=null;
        TransferWizardFrame? frame=null;
        string GameTitle(string value)=>value=="Unknown"?"Game not recorded":value.StartsWith("Pokémon",StringComparison.Ordinal)?value:"Pokémon "+value;
        string Destination()=>GameTitle(saves[selectedGame].Info.Display());
        bool ConsoleLanguage()=>selectedMode==0 && member.Rep.Format.Generation is 1 or 2 && saves[selectedGame].Info.Format.StartsWith("3ds7-",StringComparison.Ordinal);
        var original=Bank.Graph.Representations.Single(r=>r.PokemonId==member.Id && r.Kind=="Original");
        string originalGame=GameTitle(Bank.Game(original));
        void Storage()
        {
            targets=Bank.Targets(saves[selectedGame].Info.Id);
            int preferred=Array.FindIndex(targets,t=>t.Box>0 && t.Free>0);
            if(preferred<0)preferred=Array.FindIndex(targets,t=>t.Free>0);
            selectedStorage=Math.Max(0,preferred);
        }
        Storage();
        TransferPreview Validate()
        {
            if(selectedStorage>=targets.Length)throw new InvalidOperationException("Choose available storage in the destination save.");
            return Bank.PreviewTransfer(saves[selectedGame].Info.Id,targets[selectedStorage].Box,returning,
                ConsoleLanguage() && selectedLanguage>0?languages[selectedLanguage]:null,
                universal:selectedMode==1,universalDecisions:wizard!.Choices);
        }
        wizard=new(Validate,(plan,consent)=>Bank.Transfer(plan,acceptUniversal:consent));
        wizard.Refresh();
        void Changed(string focus){wizard.DestinationChanged();frame?.Refresh(focus);}
        void Choose(string key,string? value,string focus){wizard.Choose(key,value);frame?.Refresh(focus);}
        ComboBox Select(string name,string label,string[] items,int selected,Action<int> changed)
        {
            var combo=Options(label,items,selected);combo.Name=name;combo.MaxDropDownHeight=260;
            combo.ItemTemplate=new FuncDataTemplate<string>((value,_)=>{
                var text=Txt(value??"",14);
                text.MaxWidth=Math.Clamp(combo.Bounds.Width>0?combo.Bounds.Width-56:340,160,500);
                return text;
            });
            combo.SelectionChanged+=(_,_)=>changed(combo.SelectedIndex);
            return combo;
        }
        Control Summary()
        {
            int.TryParse(member.A.Species,out int species);
            return Columns("88,*",SpriteImage(species,member.Species,member.A.Form,member.A.Shiny==true,80,member.A.Gender),
                Stack(4,Txt(member.Heading,20,bold:true),Txt(member.Summary,14,P.Soft),Txt("Original save · "+originalGame,14,P.Soft)));
        }
        Control DestinationPage()
        {
            var mode=Select("TransferMode","Transfer mode",["Authentic Transfer","Universal Transfer"],selectedMode,i=>{
                if(i<0)return;selectedMode=i;Changed("TransferMode");
            });
            var game=Select("DestinationSave","Destination save",saves.Select(s=>$"{GameTitle(s.Info.Display())} · {s.Info.Trainer}\n{s.Info.Filename}").ToArray(),selectedGame,i=>{
                if(i<0)return;selectedGame=i;Storage();Changed("DestinationSave");
            });
            var storage=Select("DestinationStorage","Destination storage",targets.Select(t=>$"{t.Name} · {t.Free} of {t.Capacity} spaces free").ToArray(),
                targets.Length==0?-1:selectedStorage,i=>{if(i<0)return;selectedStorage=i;Changed("DestinationStorage");});
            var pane=Stack(14,Summary(),Rule(),Explain(Txt("How would you like to transfer?",16,bold:true),HelpTopic.UniversalTransfer),mode,
                selectedMode==1?Txt(TransferWizardText.UniversalExplanation,14):Txt("Uses Dexarium's existing game transfer rules. Unsupported routes will be explained before you continue.",14),
                Txt("Destination save",16,bold:true),game,
                Txt($"Available spaces · party {targets.Where(t=>t.Box==0).Sum(t=>t.Free)} · PC {targets.Where(t=>t.Box>0).Sum(t=>t.Free)}",14,P.Soft),
                Txt("Storage",16,bold:true),storage);
            if(targets.Length>selectedStorage){
                var target=targets[selectedStorage];
                pane.Children.Add(Txt(target.Free>0?$"Destination slot · {target.Name}, first empty slot {target.FirstFree??target.Used+1:D2}":"This storage is full. Choose another box or save.",14,target.Free>0?P.Soft:P.Accent));
            }
            if(ConsoleLanguage()){
                pane.Children.Add(Txt("Virtual Console language",16,bold:true));
                pane.Children.Add(Txt("Confirm the language only if this came from a Virtual Console game.",14));
                pane.Children.Add(Select("ConsoleLanguage","Virtual Console source language",["Choose a language","English","French","Italian","German","Spanish"],selectedLanguage,i=>{
                    if(i<0)return;selectedLanguage=i;Changed("ConsoleLanguage");
                }));
            }
            return pane;
        }
        Control Advanced()=>ReadableUi.Fold(VisualTheme,"Advanced details and full diagnostics",()=>
        {
            var detail=ReadableUi.Stack();
            if(wizard.DiagnosticError!=null)detail.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Error,"Validation or write error",wizard.DiagnosticError));
            if(wizard.Preview is {} plan){
                if(plan.Blocked!=null)detail.Children.Add(ReadableUi.Fold(VisualTheme,"Full blocking diagnostic",()=>Txt(plan.Blocked,14,P.Error)));
                if(!string.IsNullOrWhiteSpace(plan.Warning))detail.Children.Add(ReadableUi.Fold(VisualTheme,"Complete conversion notes",()=>{
                    var notes=ReadableUi.Stack();
                    foreach(var paragraph in UniversalText.Paragraphs(plan.Warning))notes.Children.Add(ReadableUi.Card(VisualTheme,"Conversion note",Txt(paragraph)));
                    return notes;
                }));
                detail.Children.Add(ReadableUi.Fold(VisualTheme,"All changed fields",()=>ChangeGroups(plan.Changes,true)));
                foreach(var issue in plan.Plan?.Issues??[]){
                    var entry=issue;
                    detail.Children.Add(ReadableUi.Fold(VisualTheme,entry.Title+" · "+entry.Kind,()=>ReadableUi.Comparison(VisualTheme,entry.Title,
                        entry.Before??"No earlier value supplied",entry.After??"No destination value supplied",entry.Explanation)));
                }
                if(plan.Plan?.Item is {} item)detail.Children.Add(ReadableUi.Fold(VisualTheme,"Held item and Bag availability",()=>ReadableUi.Stack(
                    ReadableUi.Status(VisualTheme,UiTone.Information,"Item history",item.Explanation),
                    ReadableUi.Status(VisualTheme,UiTone.Attention,"Bag deposit unavailable",item.Bag.Reason))));
                foreach(var move in plan.Moves){
                    var entry=move;
                    detail.Children.Add(ReadableUi.Fold(VisualTheme,entry.Name+" · learning evidence",()=>{
                        var evidence=ReadableUi.Stack(ReadableUi.Card(VisualTheme,"Original move data",
                            ReadableUi.Value(VisualTheme,"Move ID",entry.Original.ToString()),ReadableUi.Value(VisualTheme,"Remaining PP",entry.PP.ToString()),
                            ReadableUi.Value(VisualTheme,"PP Ups",entry.PPUps.ToString()),Txt(entry.Reason)));
                        foreach(var candidate in entry.Candidates)evidence.Children.Add(ReadableUi.Card(VisualTheme,candidate.Name,
                            Txt(candidate.Method,14,P.Soft),Txt(candidate.Reason)));
                        return evidence;
                    }));
                }
                foreach(var q in plan.Decisions)detail.Children.Add(ReadableUi.Comparison(VisualTheme,UniversalText.Label(q.Key),
                    UniversalText.Value(q.Earlier),UniversalText.Value(q.Current),"Earlier and later versions are retained. The selected version controls this transfer.","Both versions saved","Earlier","Later edit"));
            }
            return detail;
        });
        string RestorationValue(UniversalDecision q,UniversalValue value)
        {
            // Numeric encodings of linked traits are kept in advanced details.
            if(q.Key is "PID" or "DV16" or "SID16" or "Version" or "MetLocation" or "Ability" or "AbilityNumber" || q.Key.StartsWith("raw.",StringComparison.Ordinal))return "See advanced details";
            if(q.Key is "Move1" or "Move2" or "Move3" or "Move4" && value.Value is {} json && json.TryGetUInt16(out var id))
                return id==0?"No move":Bank.MoveName(id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return UniversalText.Value(value);
        }
        Control PreparePage()
        {
            var pane=Stack(14);
            var plan=wizard.Preview;
            if(plan==null){pane.Children.Add(Txt("Go Back to review the destination. It could not be checked.",15,P.Accent));return pane;}

            var unresolvedIssues=plan.Plan?.Issues.Where(i=>i.Kind==CompatibilityKind.Impossible || i.Kind==CompatibilityKind.Choice && !i.Resolved)
                .Where(i=>!i.Key.StartsWith("move.",StringComparison.Ordinal) && !i.Key.StartsWith("restore.",StringComparison.Ordinal)).ToArray()??[];
            foreach(var issue in unresolvedIssues){
                pane.Children.Add(ReadableUi.Status(VisualTheme,issue.Kind==CompatibilityKind.Impossible?UiTone.Error:UiTone.Attention,
                    issue.Kind==CompatibilityKind.Impossible?"Transfer blocked":"Decision needed",TransferWizardText.Blocker(issue,Destination())));
                if(issue.Key=="item.action")pane.Children.Add(Command("Keep the item in Dexarium",()=>Choose("item.action","preserve","WizardHeading")));
            }
            if(!plan.Compatible && unresolvedIssues.Length==0 && wizard.Unresolved==0)
                pane.Children.Add(Txt("A destination check has not passed. See the diagnostic details, or go Back to choose another destination.",14,P.Accent));
            if(plan.Decisions.Length>0){
                pane.Children.Add(Txt("Which saved version should this game use?",16,bold:true));
                pane.Children.Add(Txt("You edited some details after an earlier transfer. Choose whether to keep those edits or use the earlier values.",14));
                foreach(var q in plan.Decisions){
                    var card=ReadableUi.Card(VisualTheme,TransferWizardText.Field(q.Key),
                        ReadableUi.Status(VisualTheme,wizard.Choices.ContainsKey(q.Key)?UiTone.Information:UiTone.Attention,
                            wizard.Choices.ContainsKey(q.Key)?"Selected · final approval needed":"Decision needed"),
                        ReadableUi.Value(VisualTheme,"Earlier",RestorationValue(q,q.Earlier)),ReadableUi.Value(VisualTheme,"Later edit",RestorationValue(q,q.Current)));
                    var choices=(StackPanel)card.Child!;
                    string name="Restore_"+q.Key;
                    choices.Children.Add(Select(name,"Saved version for "+TransferWizardText.Field(q.Key),
                        ["Choose a version","Keep my later edit","Use my earlier value"],
                        wizard.Choices.GetValueOrDefault(q.Key) switch {"current"=>1,"earlier"=>2,_=>0},i=>Choose(q.Key,i==0?null:i==1?"current":"earlier",name)));
                    pane.Children.Add(card);
                }
            }
            var conflicts=plan.Moves.Where(m=>m.State!=UniversalMoveState.Compatible || m.Choice!=null).ToArray();
            if(conflicts.Any(m=>!m.Resolved))pane.Children.Add(Command("Suggest verified replacements",()=>{wizard.SuggestMoves();frame?.Refresh("WizardHeading");}));
            foreach(var move in conflicts){
                var card=ReadableUi.Card(VisualTheme,move.Name,
                    ReadableUi.Status(VisualTheme,move.Resolved?UiTone.Information:UiTone.Attention,TransferDetails.MoveState(move)),
                    Txt(TransferWizardText.MoveReason(move,Destination())));
                var choices=(StackPanel)card.Child!;
                if(!move.Resolved && move.Candidates.FirstOrDefault() is {} suggested)
                    choices.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Attention,"Suggested · not selected",suggested.Name+" · "+suggested.Type+". "+TransferWizardText.Acquisition(suggested.Method)));
                else if(!move.Resolved)choices.Children.Add(Txt("No verified replacement is available with the other choices. You can leave this move out if another usable move remains, or cancel.",14,P.Soft));
                if(move.Resolved)choices.Children.Add(ReadableUi.Value(VisualTheme,"Chosen result",move.Result??"Not ready"));
                var labels=new List<string>{"Choose what to do"};var values=new List<string?>{null};
                foreach(var candidate in move.Candidates){
                    labels.Add($"{candidate.Name} · {candidate.Type}\n{TransferWizardText.Acquisition(candidate.Method)}");
                    values.Add(candidate.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                if(move.State==UniversalMoveState.HistoryRequired){labels.Add("Keep "+move.Name+" · I accept that its learning history is unverified");values.Add("history");}
                labels.Add("Leave this move out");values.Add("0");
                string name="Move_"+move.Slot;
                choices.Children.Add(Select(name,"Choice for "+move.Name,labels.ToArray(),Math.Max(0,values.IndexOf(move.Choice)),i=>Choose(move.Key,values.ElementAtOrDefault(i),name)));
                pane.Children.Add(card);
            }
            if(plan.Plan?.Item is {} item && item.Custody.Length>0){
                pane.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Information,"Held item · tracked separately",TransferWizardText.ItemSummary(item)));
            }
            pane.Children.Add(ReadableUi.Fold(VisualTheme,"Other adjustments · handled automatically",()=>ChangeGroups(plan.Changes,false)));
            return pane;
        }
        Control ReviewPage()
        {
            var pane=Stack(14,Summary());var plan=wizard.Preview;
            if(plan==null)return pane;
            pane.Children.Add(Txt("Where it will go",16,bold:true));
            pane.Children.Add(Txt($"{Destination()} · {saves[selectedGame].Info.Trainer}\n{plan.Target.Name} · slot {plan.Target.FirstFree??plan.Target.Used+1:D2}",15));
            pane.Children.Add(Txt("Moves · before and after",16,bold:true));
            var moveRows=TransferDetails.Moves(plan,member.A.Moves??[],Bank.MoveName);
            if(moveRows.Length==0)pane.Children.Add(Txt("No moves stored",14,P.Soft));
            foreach(var move in moveRows)pane.Children.Add(ReadableUi.Comparison(VisualTheme,$"Move {move.Slot}",move.Before,move.After,
                move.Before==move.After?"Kept unchanged.":"Uses the choice reviewed in Prepare.",beforeLabel:"Before this transfer",afterLabel:"In the destination"));
            if(plan.Plan?.Item is {} item){
                var before=plan.Plan.Issues.FirstOrDefault(i=>i.Key=="item")?.Before?.Replace("No held-item field","No held item",StringComparison.Ordinal);
                pane.Children.Add(ReadableUi.Comparison(VisualTheme,"Held item",before??"No held item",item.DestinationName,
                    "An item can be attached, remembered in Dexarium, or unavailable for automatic restoration.",TransferWizardText.ItemSummary(item),"Before this transfer","In the destination"));
            }
            if(plan.Changes.Length>0)pane.Children.Add(ReadableUi.Fold(VisualTheme,"Other adjustments · compare individual values",()=>ChangeGroups(plan.Changes,false)));
            if(plan.Universal){
                pane.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Attention,"Unofficial conversion · approval required",
                    $"This is a custom conversion for {Destination()}. It may not match official Pokémon rules; checks cannot prove how it was obtained."));
                if(TransferWizardText.OriginWarning(plan) is {} warning)pane.Children.Add(ReadableUi.Card(VisualTheme,"Original game and destination labels",Txt(warning)));
                else if(plan.Plan?.Issues.FirstOrDefault(i=>i.Key=="provenance") is {} history && history.After!=null)
                    pane.Children.Add(Txt(TransferWizardText.Plain(history.After),14,P.Soft));
                pane.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Information,"Original information preserved",TransferWizardText.Preservation));
            }else if(!string.IsNullOrWhiteSpace(plan.Warning)){
                // Existing rules and their warnings are unchanged. Long reports
                // remain available in the advanced view on this same page.
                pane.Children.Add(Txt("Game transfer rules apply. Review any warnings in the details below before confirming.",14));
                pane.Children.Add(Txt(TransferWizardText.Preservation,14));
            }
            pane.Children.Add(Txt("After success, this Pokémon leaves the Bank. Use Export working in the save view to use the updated save in your game.",14,P.Soft));
            return pane;
        }
        Control Render(TransferStep step)
        {
            var content=step switch {TransferStep.Destination=>DestinationPage(),TransferStep.Prepare=>PreparePage(),_=>ReviewPage()};
            return Stack(20,content,Advanced());
        }
        var dialog=new Window {Title=returning?"Return to save":"Transfer to save",Width=640,Height=Math.Min(680,Math.Max(360,Bounds.Height-40)),
            MinWidth=400,MinHeight=320,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Ink(P.Ground),RequestedThemeVariant=RequestedThemeVariant};
        frame=new(wizard,Render,(label,action)=>Command(label,action,primary:label is "Next" or "Transfer"),text=>Txt(text,14),
            ()=>dialog.Close(true),()=>dialog.Close(false),VisualTheme);
        dialog.Content=Box(frame,20,P.Ground);
        dialog.Opened+=(_,_)=>frame.Refresh();
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape){wizard.Cancel();dialog.Close(false);e.Handled=true;}};
        dialog.Closed+=(_,_)=>{if(!wizard.Completed)wizard.Cancel();};
        await dialog.ShowDialog<bool>(this);
        if(wizard.Completed)vm.BankChanged($"Transferred {member.Species} to {saves[selectedGame].Info.Display()} · {targets[selectedStorage].Name}");
    }
}
