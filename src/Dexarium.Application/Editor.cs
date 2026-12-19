using Dexarium.Domain;

namespace Dexarium.Application;

// A preview owns its draft bytes. Only AcceptEdit can publish them.
public sealed class EditPreview
{
    internal EditPreview(string revision,PokemonRepresentation source,PokemonLocation anchor,
        SourceSlot? slot,bool crystal,EditorSheet sheet,RepairResult result,bool undo=false,string actions="")
    {
        Revision=revision; Source=source; Anchor=anchor; Slot=slot; Crystal=crystal;
        Sheet=sheet; Result=result; Undo=undo; Actions=actions;
    }
    internal string Revision {get;}
    internal PokemonRepresentation Source {get;}
    internal PokemonLocation Anchor {get;}
    internal RepairResult Result {get;}
    internal bool Crystal {get;}
    public string Actions {get;}
    public SourceSlot? Slot {get;}
    public EditorSheet Sheet {get;}
    public bool Undo {get;}
    public bool CanUndo=>Source.Kind=="Edited" && Source.ParentId!=null;
    public LegalityResult Before=>Result.Before;
    public LegalityResult After=>Result.After;
    public IReadOnlyList<FieldChange> Changes=>Result.Changes;
}

public sealed partial class Library
{
    IEntityEditor Editor=>codec as IEntityEditor??throw new InvalidOperationException("No editor for this format.");

    public EditPreview EditBank(Guid member)
    {
        var rep=RepairSource(member);
        return StartEdit(rep,Bank.Current(member),null,rep.Format.Game=="Crystal" ||
            Current!.AllSaves.Any(s=>s.Info.Id==rep.Source?.SaveId && s.Info.Format=="gb-c"));
    }

    public EditPreview EditSlot(SourceSlot slot)
    {
        var (rep,anchor,_,report,_)=ResolveSlot(slot);
        return StartEdit(rep,anchor,slot,report.Format=="gb-c");
    }

    (PokemonRepresentation,PokemonLocation,Original,Analysis,Monster) ResolveSlot(SourceSlot slot)
    {
        if(adapter is not ITransferStorage writer || adapter is not ILegalitySource reader)
            throw new InvalidOperationException("This save adapter does not support editing.");
        var save=Current!.Saves.Single(s=>s.Info.Id==slot.SaveId);
        var data=save.WorkingBytes??save.Bytes;
        if(!data.AsSpan().SequenceEqual(Rebuild(writer,Bank,save)))
            throw new InvalidDataException("Working save changed. Reopen the archive.");
        var report=Analyze(save);
        var monster=report.Pokemon.Single(m=>m.Box==slot.Box && m.Slot==slot.Slot);
        var raw=reader.ReadSlot(data,report,monster);
        var candidate=WorkingSource(slot.SaveId,true).Single(c=>c.Source==slot);
        var id=candidate.Capture!.Value;
        var original=Bank.Representations.Single(r=>r.PokemonId==id && r.Kind=="Original");
        var anchor=original.Source?.SaveId==slot.SaveId && !RemovedSlots(Bank,slot.SaveId).ContainsKey(original.Source)
            ?Bank.Locations.Single(l=>l.PokemonId==id && l.Kind=="OriginalSave")
            :Bank.Current(id);
        if(anchor.SaveId!=slot.SaveId)throw new InvalidDataException("Unrecognized working location.");
        var root=anchor.Kind=="OriginalSave"?original.Id:ActiveArrivals(Bank,slot.SaveId).Single(h=>h.To==anchor.Id).RepresentationId;
        var version=Bank.WorkingVersion(anchor.Id,root);
        var rep=Bank.Representations.Single(r=>r.Id==version && r.PokemonId==id);
        if(rep.Format.Id!=raw.Format || Digest.Hash(raw.Bytes)!=rep.Sha256)
            throw new InvalidDataException("The selected slot no longer matches the archive.");
        return (rep,anchor,save,report,monster);
    }

    EditPreview StartEdit(PokemonRepresentation rep,PokemonLocation anchor,SourceSlot? slot,bool crystal)
    {
        var data=Bank.Binaries[rep.Sha256].ToArray();
        var status=CheckLegality(rep.Format.Id,data);
        if(status.Status==LegalityStatus.Unavailable)throw new InvalidOperationException(status.FirstIssue);
        var sheet=Editor.InspectEntity(rep.Format.Id,data,crystal);
        return new(revision!,rep,anchor,slot,crystal,sheet,new(RepairOutcome.NoChanges,"",status,status,[],data));
    }

    void CheckEdit(EditPreview draft)
    {
        if(draft.Revision!=revision || !Bank.Representations.Contains(draft.Source) ||
            Digest.Hash(Bank.Binaries[draft.Source.Sha256])!=draft.Source.Sha256)
            throw new InvalidOperationException("The archive changed. Open the editor again.");
    }

    public EditPreview PreviewEdit(EditPreview draft,IReadOnlyDictionary<string,string> fields)
    {
        CheckEdit(draft);
        var data=Editor.EditEntity(draft.Source.Format.Id,draft.Result.Bytes!,draft.Crystal,fields);
        return UpdateDraft(draft,data,draft.Actions);
    }

    public EditPreview PreviewEditorFix(EditPreview draft,Repair operation,bool confirmedRebuild=false)
    {
        CheckEdit(draft);
        var format=draft.Source.Format.Id;
        var data=draft.Result.Bytes!;
        if(operation==Repair.Rebuild)
        {
            if(!confirmedRebuild || draft.After.Status!=LegalityStatus.Illegal)
                throw new InvalidOperationException("Rebuild requires separate confirmation.");
            var first=Repairs.PreviewRepair(format,data,Repair.Preserve);
            if(first.After.Status!=LegalityStatus.Illegal || first.Bytes!=null)
                throw new InvalidOperationException("Review the preservation fix first.");
        }
        var fix=Repairs.PreviewRepair(format,data,operation);
        if(fix.Bytes==null)throw new InvalidOperationException(fix.Message);
        return UpdateDraft(draft,fix.Bytes,draft.Actions+" · "+operation);
    }

    public EditPreview PreviewUndo(EditPreview draft)
    {
        CheckEdit(draft);
        if(!draft.CanUndo)throw new InvalidOperationException("No earlier edit.");
        var parent=Bank.Representations.Single(r=>r.Id==draft.Source.ParentId && r.PokemonId==draft.Source.PokemonId);
        if(parent.Format!=draft.Source.Format)throw new InvalidOperationException("Undo across formats is unavailable.");
        return UpdateDraft(draft,Bank.Binaries[parent.Sha256],"",true);
    }

    EditPreview UpdateDraft(EditPreview draft,byte[] data,string actions,bool undo=false)
    {
        var source=draft.Source;
        var result=Editor.CompareEdit(source.Format.Id,Bank.Binaries[source.Sha256],data);
        return new(draft.Revision,source,draft.Anchor,draft.Slot,draft.Crystal,
            Editor.InspectEntity(source.Format.Id,data,draft.Crystal),result,undo,actions);
    }

    public LegalityResult AcceptEdit(EditPreview draft)
    {
        CheckEdit(draft);
        if(draft.Changes.Count==0)throw new InvalidOperationException("No fields changed.");
        var source=draft.Source;
        var data=draft.Result.Bytes!;
        var checkedResult=Repairs.Recheck(source.Format.Id,data);
        if(checkedResult.Status!=draft.After.Status || !checkedResult.Issues.SequenceEqual(draft.After.Issues))
            throw new InvalidOperationException("Checks changed. Preview again.");
        var g=Bank.ForAppend();
        var member=g.Pokemon.Single(p=>p.Id==source.PokemonId);
        var version=draft.Undo?g.Representations.Single(r=>r.Id==source.ParentId):
            g.Attach(member.Id,source.Id,"Edited",source.Format,data,
                draft.Result.Attributes! with {Additional=UniversalPreservation.EditExtensions(source.Attributes)});
        if(!draft.Undo)g.History.RemoveAt(g.History.Count-1);
        if(draft.Anchor.Kind!="OriginalSave")
            g.Pokemon[g.Pokemon.IndexOf(member)]=member with {Preferred=version.Id};
        var action=draft.Slot==null?(draft.Undo?"Undo Bank edit":"Edit Bank Pokémon"):
            (draft.Undo?CollectionData.WorkingUndo:CollectionData.WorkingEdit);
        g.History.Add(new PokemonHistory(Guid.NewGuid(),member.Id,version.Id,action,DateTimeOffset.UtcNow,draft.Anchor.Id,draft.Anchor.Id)
            {Warning=$"{draft.Before.Status} → {draft.After.Status}{draft.Actions} · "+string.Join(", ",draft.Changes.Select(c=>c.Field))});
        var next=Current! with {Data=g};
        if(draft.Slot is {} slot)
        {
            var save=next.Saves.Single(s=>s.Info.Id==slot.SaveId);
            var writer=(ITransferStorage)adapter;
            if(!(save.WorkingBytes??save.Bytes).AsSpan().SequenceEqual(Rebuild(writer,Bank,save)))
                throw new InvalidDataException("Working save changed.");
            var rebuilt=Rebuild(writer,g,save);
            var report=adapter.Read(rebuilt);
            var target=report.Pokemon.Single(m=>m.Box==slot.Box && m.Slot==slot.Slot);
            var stored=((ILegalitySource)adapter).ReadSlot(rebuilt,report,target);
            if(stored.Format!=version.Format.Id || !stored.Bytes.AsSpan().SequenceEqual(data))
                throw new InvalidDataException("Edited slot verification failed.");
            next=next with {Saves=next.Saves.Select(s=>s==save?s with {
                WorkingBytes=rebuilt.AsSpan().SequenceEqual(save.Bytes)?null:rebuilt}:s).ToArray()};
        }
        Publish(next);
        return checkedResult;
    }
}
