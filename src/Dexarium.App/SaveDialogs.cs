using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Dexarium.Domain;

namespace Dexarium.App;

public sealed partial class Shell
{
    string SaveLabel(Original save,int index)=>
        $"{index+1}. {save.Info.Display()} · {save.Info.Filename} · {vm.Details(save).PlayTime}";

    async Task ImportSaveFile(string path,string? game=null)
    {
        vm.Run(()=>vm.Import(path,game),"Verified and loaded.");
        await ResolveSaveConflict(game);
    }

    async Task ResolveSaveConflict(string? game=null)
    {
        if(vm.Conflict is not {} conflict)return;
        var info=conflict.Incoming;
        var matches=conflict.Matches;
        var dialog=new Window
        {
            Title="Matching trainer",Width=620,Height=424,MinWidth=500,MinHeight=280,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Ink(P.Ground),RequestedThemeVariant=RequestedThemeVariant
        };
        var target=Options("Existing save",matches.Select(SaveLabel).ToArray());
        var knownGame=game??info.Game;
        var pane=Stack(12,Txt("Matching trainer",22,bold:true),
            Txt($"{info.Trainer} · ID {info.TrainerId:D5} · Generation {conflict.Generation}",16,P.Focus,true),
            Stack(2,Txt($"Incoming · {info.Display()}"),Code(info.Filename)),Rule(),Txt("Existing save to replace"),target);
        var detail=Txt("");
        pane.Children.Add(detail);
        pane.Children.Add(Txt("Overwrite moves the selected save and its working copy to Recover saves. Keep both creates a separate profile.",14,P.Soft));
        var cancel=Command("Cancel",()=>dialog.Close("cancel"));
        var link=Command("Link filename",()=>dialog.Close("link"));
        var replace=Command("Overwrite existing",()=>dialog.Close("replace"));
        var keep=Command("Keep both",()=>dialog.Close("keep"),primary:true);
        void Update()
        {
            if(target.SelectedIndex<0)return;
            var old=matches[target.SelectedIndex];
            bool identical=old.Info.Hash==info.Hash;
            link.IsVisible=(knownGame==null || knownGame==old.Info.Display()) && identical && !old.Info.HasFilename(info.Filename);
            detail.Text=$"{(identical?"Identical original":"Different original")} · {vm.Details(old).Pokemon.Length} Pokémon"+
                (old.WorkingBytes!=null?" · Working changes":"");
        }
        target.SelectionChanged+=(_,_)=>Update();
        Update();
        var buttons=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0)};
        foreach(var button in new[]{cancel,link,replace,keep})
        {
            button.Margin=new Thickness(3);
            buttons.Children.Add(button);
        }
        DockPanel.SetDock(buttons,Dock.Bottom);
        dialog.Content=Box(new DockPanel {Children={buttons,Scroll(pane)}},20,P.Ground);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)dialog.Close("cancel");};
        var choice=await dialog.ShowDialog<string?>(this);
        if(vm.Conflict!=conflict)return;
        try
        {
            switch(choice)
            {
                case "replace":
                    vm.Run(()=>vm.ResolveImport(matches[target.SelectedIndex].Info.Id),"Previous version available in Recover saves.");
                    break;
                case "keep":
                    vm.Run(()=>vm.ResolveImport(null),"Kept both saves.");
                    break;
                case "link":
                    vm.Run(()=>vm.Associate(matches[target.SelectedIndex].Info.Id),"Filename linked.");
                    break;
                default:
                    vm.Run(vm.DismissDuplicate,"Import cancelled.");
                    break;
            }
        }
        finally {vm.DismissDuplicate();}
    }

    async Task RemoveSave(Metadata info)
    {
        bool referenced=vm.Referenced(info.Id);
        var description=referenced
            ?"Pokémon records reference this save. Its original, working copy and history will remain in Recover saves."
            :"This permanently deletes the unreferenced record from this archive. External files are untouched.";
        if(!await Ask(referenced?"Remove from library?":"Permanently delete save?",
            Stack(12,Stack(2,Txt(info.Display(),16,bold:true),Code(info.Filename)),Txt($"{info.Trainer} · ID {info.TrainerId:D5}"),
                Txt(description,14,P.Soft)),referenced?"Remove":"Delete permanently",330))return;
        vm.Run(()=>vm.RemoveSave(info.Id,!referenced),referenced?"Removed · available in Recover saves.":"Deleted save.");
    }

    async Task DeleteSave(Metadata info)
    {
        int displaced=vm.Bank.Enabled?vm.Bank.Graph.Locations.Count(l=>l.SaveId==info.Id && l.Until==null && l.Kind=="WorkingSave"):0;
        var pane=Stack(12,Stack(2,Txt(info.Display(),16,bold:true),Code(info.Filename)),Txt($"{info.Trainer} · ID {info.TrainerId:D5}"),
            Txt("Deletes the original and working save from this archive. Recover saves cannot undo this. Bank Pokémon, external files and existing backup copies are separate.",14,P.Soft));
        if(displaced>0)pane.Children.Add(Txt($"{displaced} transferred Pokémon will be available in Bank → Restore.",14,P.Focus));
        if(await Ask("Permanently delete save?",pane,"Delete permanently",370))
            vm.Run(()=>vm.DeleteSavePermanently(info.Id),"Save deleted permanently from this archive.");
    }

    async Task RecoverSave()
    {
        var copies=vm.Retained;
        var picker=Options("Save to restore",copies.Select((s,i)=>s.Info.RetainedAs+" · "+SaveLabel(s,i)).ToArray());
        var action=Options("Action",["Restore as a separate save","Delete permanently…"]);
        if(!await Ask("Recover saves",Stack(12,picker,action),"Continue",300))return;
        var info=copies[picker.SelectedIndex].Info;
        if(action.SelectedIndex==1)await DeleteSave(info);
        else vm.Run(()=>vm.RestoreSave(info.Id),"Restored save.");
    }
}
