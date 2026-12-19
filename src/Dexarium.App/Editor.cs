using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Presentation;

namespace Dexarium.App;

public sealed partial class Shell
{
    Control EditInput(EditField field,Dictionary<string,Func<string>> read)
    {
        Control control;
        var detail=Txt("",12,P.Soft);
        if(field.Options is {} options)
        {
            int index=Array.FindIndex(options,o=>o.Value.ToString()==field.Value);
            if(options.Length>12 || field.Key.StartsWith("move"))
            {
                var search=new AutoCompleteBox {
                    ItemsSource=options,MinimumPrefixLength=0,FilterMode=AutoCompleteFilterMode.Contains,
                    Text=options[index].Label,Watermark="Search by name",MinHeight=34
                };
                EditOption? Selected()=>search.Text==options[index].Label?options[index]:options.FirstOrDefault(o=>o.Label.Equals(search.Text?.Trim(),StringComparison.OrdinalIgnoreCase));
                read[field.Key]=()=>Selected()?.Value.ToString()??throw new ArgumentException("Select a listed "+field.Label.ToLowerInvariant()+".");
                detail.Text=options[index].Detail;
                search.TextChanged+=(_,_)=>detail.Text=Selected()?.Detail;
                control=search;
            }
            else
            {
                var combo=Options(field.Label,options.Select(o=>o.Label).ToArray(),index);
                read[field.Key]=()=>combo.SelectedIndex>=0?options[combo.SelectedIndex].Value.ToString():field.Value;
                control=combo;
            }
        }
        else
        {
            var text=Input(field.Label,field.Value);
            read[field.Key]=()=>text.Text??"";
            control=text;
        }
        AutomationProperties.SetName(control,field.Label);
        Control label=Txt(field.Label,13,P.Soft,true);
        HelpTopic? help=field.Key switch {
            "shiny"=>HelpTopic.DVs,"level"=>HelpTopic.Experience,"trainer"=>HelpTopic.Trainer,
            "location"=>HelpTopic.Met,"strain"=>HelpTopic.Pokerus,"rate"=>HelpTopic.CatchRate,
            "pp0"=>HelpTopic.MovePP,"dv1"=>HelpTopic.Training,"form"=>HelpTopic.Forms,_=>null
        };
        if(help.HasValue)label=Explain(label,help.Value);
        return field.Key.StartsWith("move")?Stack(3,label,control,detail):Stack(3,label,control);
    }

    Control EditTabs(EditPreview draft,Dictionary<string,Func<string>> read)
    {
        var tabs=new List<TabItem>();
        foreach(var group in draft.Sheet.Fields.GroupBy(f=>f.Group))
        {
            var panel=Stack(10);
            var fields=group.ToDictionary(f=>f.Key,f=>EditInput(f,read));
            if(group.Key=="Moves")
            {
                for(int i=0;i<4;i++)panel.Children.Add(Columns("*,10,90,10,88",fields[$"move{i}"],new Border(),
                    fields[$"pp{i}"],new Border(),fields[$"up{i}"]));
            }
            else if(group.Key=="Stats")
            {
                panel.Children.Add(Explain(Stamp("Stats",P.Accent),HelpTopic.Stats));
                foreach(var (name,value) in draft.Sheet.Stats)
                    panel.Children.Add(Columns("100,*,48",Txt(name,13),new ProgressBar {
                        Maximum=Math.Max(350,value),Value=value,Height=7,Foreground=Ink(P.Good),
                        Background=Ink(P.Line),VerticalAlignment=VerticalAlignment.Center},Caption(" "+value)));
                panel.Children.Add(Rule());
                if(!fields.ContainsKey("dv0"))panel.Children.Add(Columns("*,10,*",Txt($"HP DV · {draft.Sheet.HpDV} (calculated)",13,P.Soft),new Border(),fields["ev0"]));
                for(int i=fields.ContainsKey("dv0")?0:1;i<=(fields.ContainsKey("dv5")?5:4);i++)panel.Children.Add(Columns("*,10,*",fields[$"dv{i}"],new Border(),fields[$"ev{i}"]));
            }
            else foreach(var pair in fields.Values.Chunk(2))
                panel.Children.Add(Columns("*,12,*",pair[0],new Border(),pair.Length==2?pair[1]:new Border()));
            panel.Margin=new Thickness(4,12,4,12);
            tabs.Add(new TabItem{Header=group.Key,Content=Scroll(panel)});
        }
        return new TabControl{ItemsSource=tabs,SelectedIndex=0};
    }

    async Task EditPokemon(EditPreview initial)
    {
        var draft=initial;
        var dialog=new Window {
            Title="Pokémon editor",Width=680,Height=708,MinWidth=584,MinHeight=460,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Ink(P.Ground),RequestedThemeVariant=RequestedThemeVariant
        };
        var error=Txt("",14,P.Accent,true);
        var body=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};
        var heading=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var actions=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch};
        var footer=Stack(8,error,actions);
        DockPanel.SetDock(footer,Dock.Bottom);
        dialog.Content=Box(new DockPanel {Children={footer,Above(heading,body)}},18,P.Ground);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)dialog.Close(false);};
        void Try(Action action)
        {
            error.Text="";
            try {action();}
            catch(Exception ex) when(ex is not OutOfMemoryException){error.Text=ex.Message;}
        }
        void Header()
        {
            var a=draft.Sheet.Details;
            var details=new PokemonDetails(Bank.Species(a),a);
            var place=draft.Slot is {} slot?"Working save · "+SourceName(slot):"Pokémon Bank";
            heading.Content=Stack(6,Columns("104,*,Auto",
                SpriteImage(int.Parse(a.Species!),details.Species,a.Form,a.Shiny==true,96,a.Gender),
                Stack(5,Caption(place),Txt(details.Heading,20,bold:true),Txt(details.Summary,14,P.Soft)),
                Explain(Txt(draft.After.Status.Label(),14,StatusColor(draft.After.Status),true),HelpTopic.Legality)),Rule());
        }
        void Review(EditPreview preview)
        {
            if(preview.Changes.Count==0)throw new InvalidOperationException("No changes to save.");
            draft=preview;
            Header();
            var pane=Stack(9,Txt(draft.Undo?"Undo last edit":"Review changes",20,bold:true),
                Txt($"Legality · {draft.Before.Status.Label()} → {draft.After.Status.Label()}",14,P.Soft),Rule());
            var encoded=Stack(6);
            foreach(var c in draft.Changes)
            {
                var line=ReadableUi.Comparison(VisualTheme,c.Field,c.Before,c.After,"Your proposed edit; review before accepting.",
                    "Earlier version remains available","Before","After edit");
                if(c.Field.EndsWith(" bytes"))encoded.Children.Add(line);
                else pane.Children.Add(line);
            }
            if(encoded.Children.Count>0)pane.Children.Add(new Expander{Header="Encoded names",Content=encoded});
            pane.Children.Add(LegalityDetails(draft.After));
            pane.Children.Add(Txt(draft.Slot==null?"Earlier Bank versions stay available.":"Only the working save changes. Export it to play with these changes.",14,P.Soft));
            pane.Margin=new Thickness(0,12);
            body.Content=Scroll(pane);
            actions.Content=Columns("Auto,*,Auto",Command("Discard",()=>dialog.Close(false)),
                Command("Back to editor",()=>{if(draft.Undo)draft=initial;Edit();}),
                Command(draft.Undo?"Confirm undo":"Accept changes",()=>dialog.Close(true),primary:true));
        }
        void Edit()
        {
            Header();
            var read=new Dictionary<string,Func<string>>();
            body.Content=EditTabs(draft,read);
            var fixes=new List<(string Name,Repair? Kind)>{("Manual changes",null),("Suggest moves",Repair.Moves)};
            if(draft.Sheet.Fields.Any(f=>f.Key=="location"))fixes.Add(("Correct met data",Repair.Met));
            fixes.Add(("Auto-legalize · preserve first",Repair.Preserve));
            var operation=Options("Preview operation",fixes.Select(f=>f.Name).ToArray());
            var preview=Command("Preview",()=>Try(()=>{
                var next=Bank.PreviewEdit(draft,read.ToDictionary(x=>x.Key,x=>x.Value()));
                if(fixes[operation.SelectedIndex].Kind is {} repair)
                {
                    try {next=Bank.EditorFix(next,repair);}
                    catch(InvalidOperationException) when(!next.Sheet.Fields.Any(f=>f.Key=="sid") && repair==Repair.Preserve && next.After.Status==LegalityStatus.Illegal)
                    {
                        ConfirmRebuild(next);
                        return;
                    }
                }
                Review(next);
            }),primary:true);
            var undo=Command("Undo last edit",()=>Try(()=>Review(Bank.PreviewUndo(initial))));
            undo.IsVisible=initial.CanUndo && draft==initial;
            actions.Content=Stack(7,Rule(),Columns("*,8,Auto",operation,new Border(),undo),
                Columns("Auto,*,Auto",Command("Cancel",()=>dialog.Close(false)),new Border(),preview));
        }
        void ConfirmRebuild(EditPreview next)
        {
            body.Content=Stack(16,Txt("No preservation fix found",19,bold:true),
                Txt("A new encounter can replace the nickname, trainer, level, moves, item, training and shiny status. A legal result cannot prove how it was obtained."),
                Txt("Review the rebuilt Pokémon before accepting any changes.",14,P.Soft));
            actions.Content=Columns("*,12,*",Command("Back",()=>{draft=next;Edit();}),new Border(),
                Command("Preview destructive rebuild",()=>Try(()=>Review(Bank.EditorFix(next,Repair.Rebuild,true)))));
        }
        Edit();
        if(!await dialog.ShowDialog<bool>(this))return;
        var result=Bank.AcceptEdit(draft);
        locating=(null,draft.Slot);
        try {vm.BankChanged($"{(draft.Undo?"Edit undone":"Changes saved")} · {result.Status.Label()}");}
        finally {locating=default;}
    }
}
