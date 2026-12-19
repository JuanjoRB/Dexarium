using Dexarium.Domain;

namespace Dexarium.Application;

public sealed class RepairPreview
{
    internal RepairPreview(string revision,PokemonRepresentation source,Repair operation,RepairResult result)
    {
        Revision=revision;
        Source=source;
        Operation=operation;
        Proposal=result;
    }
    internal string Revision {get;}
    internal PokemonRepresentation Source {get;}
    internal RepairResult Proposal {get;}
    public Repair Operation {get;}
    public RepairOutcome Outcome=>Proposal.Outcome;
    public string Message=>Proposal.Message;
    public LegalityResult Before=>Proposal.Before;
    public LegalityResult After=>Proposal.After;
    public IReadOnlyList<FieldChange> Changes=>Proposal.Changes;
    public bool CanAccept=>Proposal.Bytes!=null && Changes.Count!=0 && Outcome is RepairOutcome.Success or RepairOutcome.Partial;
    public bool CanRebuild=>Source.Format.Generation is not (3 or 4 or 5 or 6 or 7) && Operation==Repair.Preserve && Before.Status==LegalityStatus.Illegal &&
        After.Status==LegalityStatus.Illegal;
}

public sealed partial class Library
{
    IRepairEngine Repairs=>codec as IRepairEngine??throw new InvalidOperationException("Fixes are unavailable.");
    PokemonRepresentation RepairSource(Guid member)
    {
        if(Bank.Current(member).Kind!="Bank")throw new InvalidOperationException("Select a Pokémon in the Bank.");
        var preferred=Bank.Pokemon.Single(p=>p.Id==member).Preferred;
        var source=Bank.Representations.Single(r=>r.Id==preferred && r.PokemonId==member);
        if(Digest.Hash(Bank.Binaries[source.Sha256])!=source.Sha256)throw new InvalidDataException("Source integrity check failed.");
        return source;
    }

    public RepairPreview PreviewFix(Guid member,Repair operation)
    {
        if(operation==Repair.Rebuild)throw new InvalidOperationException("Review a preservation attempt first.");
        return Propose(RepairSource(member),operation);
    }

    RepairPreview Propose(PokemonRepresentation source,Repair operation)
    {
        var snapshot=revision!;
        var result=Repairs.PreviewRepair(source.Format.Id,Bank.Binaries[source.Sha256].ToArray(),operation);
        return new(snapshot,source,operation,result);
    }

    void VerifyPreview(RepairPreview preview)
    {
        if(preview.Revision!=revision || RepairSource(preview.Source.PokemonId)!=preview.Source)
            throw new InvalidOperationException("The archive changed. Preview the fix again.");
    }

    public RepairPreview PreviewRebuild(RepairPreview prior,bool confirmed)
    {
        VerifyPreview(prior);
        if(!confirmed || !prior.CanRebuild)throw new InvalidOperationException("Rebuilding requires separate confirmation.");
        return Propose(prior.Source,Repair.Rebuild);
    }

    public LegalityResult AcceptFix(RepairPreview preview)
    {
        VerifyPreview(preview);
        if(!preview.CanAccept)throw new InvalidOperationException("No verified changes to accept.");
        var source=preview.Source;
        var proposal=preview.Proposal;
        var bytes=proposal.Bytes!;
        var verified=Repairs.Recheck(source.Format.Id,bytes);
        if(verified.Status!=proposal.After.Status || !verified.Issues.SequenceEqual(proposal.After.Issues))
            throw new InvalidOperationException("The checks changed. Preview again.");
        var action=preview.Operation switch {
            Repair.Moves=>"Suggested moves",Repair.Met=>"Corrected met data",
            Repair.Preserve=>"Preserve-first legalization",Repair.Rebuild=>"Encounter rebuild",
            _=>throw new InvalidOperationException()
        };
        Change(g=>{
            var member=g.Pokemon.Single(x=>x.Id==source.PokemonId);
            var attributes=proposal.Attributes! with { Additional=UniversalPreservation.EditExtensions(source.Attributes) };
            var edited=g.Attach(member.Id,source.Id,"Edited",source.Format,bytes,attributes);
            g.Pokemon[g.Pokemon.IndexOf(member)]=member with {Preferred=edited.Id};
            g.History[^1]=g.History[^1] with {Action=action,Warning=$"{preview.Before.Status} → {verified.Status} · "+
                string.Join(", ",preview.Changes.Select(c=>c.Field))};
        });
        var current=RepairSource(source.PokemonId);
        return Repairs.Recheck(current.Format.Id,Bank.Binaries[current.Sha256]);
    }
}
