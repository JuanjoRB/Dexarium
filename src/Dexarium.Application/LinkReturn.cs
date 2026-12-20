using Dexarium.Domain;
namespace Dexarium.Application;

public sealed partial class Library
{
    public LinkReturnCopy PrepareLinkReturn(Guid id)
    {
        var save=Current?.Saves.Single(s=>s.Info.Id==id)??throw new InvalidOperationException("Open the source collection first.");
        var working=save.WorkingBytes??throw new InvalidOperationException("This save has no working changes to return.");
        if(Digest.Hash(save.Bytes)!=save.Info.Hash)throw new InvalidDataException("Original recovery data failed verification.");
        var origins=(save.Info.LinkHistory??[]).Where(r=>r.TitleName=="Dexarium Link 3DS" && r.BackupName=="Installed" &&
            r.SaveHash==save.Info.Hash && !r.IsZip).Select(r=>r.TitleId.ToUpperInvariant()).Distinct().ToArray();
        if(origins.Length!=1)throw new InvalidOperationException("An unambiguous installed-title import from Dexarium Link is required. Game cards are not enabled.");
        var copy=new LinkReturnCopy(origins[0],save.Info.Hash,working);
        var original=adapter.Read(save.Bytes);var report=adapter.Read(copy.CopyBytes());
        adapter.CheckTitle(original,copy.Layout.Game);adapter.CheckTitle(report,copy.Layout.Game);
        if(report.Format!=copy.Layout.Format || original.Format!=report.Format || save.Bytes.Length!=copy.Layout.Size)
            throw new InvalidDataException("The original title, working save and complete console file layout must agree.");
        return copy.WithTrainer(report.Trainer);
    }
    public LinkReturnCopy PrepareLinkSend(Guid id,string destinationTitle)
    {
        var source=Current?.Saves.Single(s=>s.Info.Id==id)??throw new InvalidOperationException("Open the collection first.");
        if(Digest.Hash(source.Bytes)!=source.Info.Hash)throw new InvalidDataException("The original source failed verification.");
        var copy=LinkReturnCopy.Existing(destinationTitle,source.WorkingBytes??source.Bytes);
        var report=adapter.Read(copy.CopyBytes());
        if(report.Format!=copy.Layout.Format || source.Info.Game is {} game && game!=copy.Layout.Game)
            throw new InvalidDataException("This save does not match the selected destination game. No conversion was performed.");
        adapter.CheckTitle(report,copy.Layout.Game);
        return copy.WithTrainer(report.Trainer);
    }

}
