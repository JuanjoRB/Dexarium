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
    Control BankInspector(BankEntry? item)
    {
        if(item==null)return Box(Stack(16,Stamp("Inspector",P.Text),Rule(),Txt("Select a Pokémon",17,bold:true),
            Txt("Use ⌘ or Shift to select several. Choose an empty slot or drag onto a box to move.",14,P.Soft),
            Txt("Click an empty slot without a selection to import from Saves.",14,P.Soft)),12,P.Surface,true);
        return PokemonInspector(item.Details,item.Origin,$"{item.Box.Name}  /  {item.Slot.Position:D2}",Bank.Training(item),Bank.Legality(item),item);
    }

    Control PokemonInspector(PokemonDetails details,string origin,string locationText,
        (string Stat,int DV,int Experience)[] stats,LegalityResult legality,BankEntry? item=null,Control? saveAction=null)
    {
        var a=details.A;
        int.TryParse(a.Species,out int species);
        var stage=new Grid {Height=152};
        stage.Children.Add(new SpecimenStage(P));
        stage.Children.Add(SpriteImage(species,details.Species,a.Form,a.Shiny==true,128,a.Gender));
        var pane=Stack(14,Columns("*,Auto",Stamp("Inspector",P.Text),Caption(species>0?$"#{species:D3}":"")),
            stage,Txt(details.Heading,19,bold:true));
        if(details.Summary.Length>0)
        {
            var summary=Txt(details.Summary,15,P.Text,true);
            pane.Children.Add(a.Shiny==true?Explain(summary,HelpTopic.Shiny):summary);
        }
        if(origin.Length>0)pane.Children.Add(Txt(origin,14,P.Soft));
        pane.Children.Add(Txt(locationText,14,P.Soft));
        pane.Children.Add(LegalityDetails(legality));
        if(item!=null)BankActions(pane,item);
        else if(saveAction!=null)pane.Children.Add(saveAction);
        if(a.Trainer!=null || a.TrainerId!=null)
        {
            pane.Children.Add(Rule());
            pane.Children.Add(Explain(Stamp("Original Trainer"),HelpTopic.Trainer));
            pane.Children.Add(Columns("*,Auto",Txt(a.Trainer??"",16,bold:true),Code(a.TrainerId==null?"":"ID "+a.TrainerId)));
        }
        if(details.Moves.Length>0)
        {
            pane.Children.Add(Stamp("Moves"));
            foreach(var move in details.Moves)pane.Children.Add(Box(Txt(Bank.MoveName(move),14,bold:true),8,P.Rail));
        }
        if(stats.Length>0)
        {
            pane.Children.Add(Rule());
            pane.Children.Add(Columns("*,32,66",Explain(Stamp("Stats"),HelpTopic.Stats),Caption(stats.Length==6?"IV":"DV"),Explain(Caption(stats.Length==6?"EV":"Exp."),HelpTopic.Training)));
            foreach(var row in stats)
                pane.Children.Add(Columns("*,32,66",Txt(row.Stat),Caption(row.DV.ToString(),P.Text),Caption(row.Experience.ToString())));
        }
        void Fold(string title,Control content)=>pane.Children.Add(new Expander {
            Header=title,Content=content,HorizontalAlignment=HorizontalAlignment.Stretch,
            HorizontalContentAlignment=HorizontalAlignment.Stretch,Padding=new Thickness(6)});
        var advanced=Stack(8);
        foreach(var (key,value) in new[]{("Form",a.Form),("Nature",a.Nature),("Ability",a.Ability),("Item",a.HeldItem),("Met",a.Met)})
            if(!string.IsNullOrWhiteSpace(value))advanced.Children.Add(ReadableUi.Value(VisualTheme,key,value));
        foreach(var (name,map) in new[]{("IV",a.IVs),("EV",a.EVs)})
            if(map!=null)foreach(var stat in map)advanced.Children.Add(ReadableUi.Value(VisualTheme,$"{stat.Key} {name}",stat.Value.ToString()));
        if(item==null)
        {
            if(advanced.Children.Count>0)Fold("Advanced",advanced);
            return Box(pane,12,P.Surface,true);
        }
        advanced.Children.Add(Explain(Txt("Representations",14,bold:true),HelpTopic.Representation));
        foreach(var rep in Bank.Graph.Representations.Where(r=>r.PokemonId==item.Id))
        {
            advanced.Children.Add(Txt(rep.Kind+" · "+rep.Format.Id,14,bold:true));
            if(rep.Source is {} source)
                advanced.Children.Add(Txt((vm.AllSaves.FirstOrDefault(s=>s.Info.Id==source.SaveId)?.Info.Filename??"Deleted save")+" · "+SourceName(source),13,P.Soft));
            var digest=Code("SHA-256 "+rep.Sha256[..12]+"…");
            ToolTip.SetTip(digest,rep.Sha256);
            advanced.Children.Add(digest);
        }
        Fold("Advanced",advanced);
        var history=Stack(10,Explain(Txt("Provenance",14,bold:true),HelpTopic.Provenance));
        foreach(var h in Bank.Graph.History.Where(h=>h.PokemonId==item.Id).Reverse())
        {
            var location=Bank.Graph.Locations.SingleOrDefault(l=>l.Id==h.To);
            var box=Bank.Graph.Boxes.FirstOrDefault(b=>b.Slots.Any(s=>s.Id==location?.SlotId));
            string place=box==null?"":$" · {box.Name} / {box.Slots.Single(s=>s.Id==location!.SlotId).Position}";
            if(h.Destination is {} dest)
                place=$" · {vm.AllSaves.FirstOrDefault(s=>s.Info.Id==dest.SaveId)?.Info.Display()??"Deleted save"} · {SourceName(dest)}";
            history.Children.Add(Stack(4,Txt((h.Action switch { "TransferToSave"=>"Transferred","ReturnToOrigin"=>"Returned","WithdrawFromSave"=>"From working save", "MoveFromSave"=>"Moved from save","ExportPK7"=>"Exported .pk7","ExportEK7"=>"Exported .ek7","ExportPK6"=>"Exported .pk6","ExportEK6"=>"Exported .ek6","ExportEK5"=>"Exported .ek5","ExportPK5"=>"Exported .pk5","ExportEK4"=>"Exported .ek4","ExportPK4"=>"Exported .pk4","ExportPK3"=>"Exported .pk3","ExportPK1"=>"Exported .pk1","ExportOriginal"=>"Exported original",_=>h.Action })+place),Caption(h.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm"))));
            if(h.Warning!=null)history.Children.Add(Txt(LegalityText.HistoryLabel(h.Warning),13,P.Soft));
            var representation=Bank.Graph.Representations.Single(r=>r.Id==h.RepresentationId);
            if(h.Action is "TransferToSave" or "ReturnToOrigin" && UniversalPreservation.Read(representation) is {} remembered){
                var conversionDetails=Stack(6,Txt("Custom conversion · "+(remembered.From.Game??"source format")+" → "+(remembered.To.Game??"destination format"),14,bold:true),
                    Txt($"Original Trainer: {remembered.Trainer.Name} · ID {remembered.Trainer.Tid:D5}",13,P.Soft),
                    Txt("These remembered values belong to this Pokémon's preserved lineage. Exported Pokémon alone do not include this history.",13,P.Soft));
                conversionDetails.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Information,"Earlier values saved"));
                conversionDetails.Children.Add(ChangeGroups(remembered.Fields,true));
                history.Children.Add(new Expander{Header="Remembered conversion values",Content=conversionDetails});
            }
        }
        Fold("History",history);
        pane.Children.Add(Command("Remove from Bank…",()=>BankAction(RemoveMembers)));
        pane.Children.Add(Command("Release…",()=>BankAction(ReleaseMembers)));
        return Box(pane,12,P.Surface,true);
    }

    void BankActions(StackPanel pane,BankEntry item)
    {
        if(Bank.Selected.Count>1)pane.Children.Add(ReadableUi.Status(VisualTheme,UiTone.Information,$"Actions affect all {Bank.Selected.Count} selected"));
        bool favorite=Bank.Selected.All(id=>Bank.Graph.Pokemon.Any(p=>p.Id==id&&p.Favorite));
        pane.Children.Add(Columns("*,4,*",Command("Move",()=>BankAction(()=>MoveSelection())),new Border(),Command("Export",()=>BankAction(ExportSelection))));
        if(Bank.Selected.Count==1)
        {
            if(Bank.Legality(item).Status!=LegalityStatus.Unavailable)
                pane.Children.Add(Command("Edit Pokémon",()=>BankAction(()=>EditPokemon(Bank.EditBank(item.Id)))));
            pane.Children.Add(Command("Legality fixes…",()=>BankAction(()=>ReviewFix(item))));
            pane.Children.Add(Command("Transfer to save",()=>BankAction(()=>TransferDialog(item,false)),primary:true));
            if(vm.Saves.Any(s=>s.Info.Id==item.Rep.Source?.SaveId))pane.Children.Add(Command("Return to origin",()=>BankAction(()=>TransferDialog(item,true))));
        }
        pane.Children.Add(Columns("*,4,*",Command(favorite?"Unstar":"Star",()=>Favorite(!favorite),"star"),new Border(),Command("Tags",()=>BankAction(Tags))));
        if(item.Identity.Tags?.Length>0)pane.Children.Add(Txt(string.Join(" · ",item.Identity.Tags),14,P.Text));
    }
}
