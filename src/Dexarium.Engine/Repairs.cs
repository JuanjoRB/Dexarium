using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

// PKMDS-Blazor service patterns, adapted for international GB records. See THIRD_PARTY_NOTICES.md.
public sealed partial class PkhexEngine : IRepairEngine
{
    PKM Decode(string format,byte[] data)=>Seventh(format)?ReadSeventh(format,data):Sixth(format)?ReadSixth(format,data):Fifth(format)?ReadFifth(format,data):Fourth(format)?ReadFourth(format,data):Third(format)?ReadThird(format,data):format.StartsWith("gb2-")
        ?Second(format,data):PokeList1.ReadFromSingle(FramePk1(format,data));

    static byte[] Encode(string format,PKM p,int length)
    {
        if(p is PK7 seven)return WriteSeventh(format,seven,length);
        if(p is PK6 six)return WriteSixth(format,six,length);
        if(p is PK5 five)return WriteFifth(format,five,length);
        if(p is PK4 ds)return WriteFourth(format,ds,length);
        if(p is PK3 third)return WriteThird(format,third,length);
        byte[] list=p is PK1 first?PokeList1.WrapSingle(first):PokeList2.WrapSingle((PK2)p);
        if(format=="pk1-int")return list;
        // List records omit both name arrays and the standalone header.
        int size=format switch {
            "gb-rb-int-party-v1"=>44,"gb-rb-int-box-v1"=>33,
            "gb2-int-party"=>48,"gb2-int-box"=>32,
            _=>throw new InvalidDataException()
        };
        return [list[1],..list.AsSpan(3,size),..list.AsSpan(list.Length-22)];
    }

    static bool SuggestMet(PKM p)
    {
        if(p is not PK7 and not PK6 and not PK5 and not PK4 and not PK3 && p is not PK2 {CaughtData: not 0} || EncounterSuggestion.GetSuggestedMetInfo(p) is not {} suggestion)
            return false;
        p.MetLocation=suggestion.Location;
        if(suggestion.Encounter is {} enc && enc.Species!=p.Species && p.CurrentLevel<=suggestion.LevelMin)
            p.CurrentLevel=(byte)(suggestion.LevelMin+1);
        p.MetLevel=suggestion.GetSuggestedMetLevel(p);
        if(p.CurrentLevel<p.MetLevel)p.CurrentLevel=p.MetLevel;
        return true;
    }

    static IEnumerable<PKM> RebuildCandidates(PKM original)
    {
        if(original is PK3 or PK4 or PK5 or PK6 or PK7)yield break;
        GameVersion[] versions=original is PK1?[GameVersion.RD,GameVersion.BU,GameVersion.YW]:
            [GameVersion.GD,GameVersion.SI,GameVersion.C];
        foreach(var enc in EncounterMovesetGenerator.GenerateEncounters(original.Clone(),ReadOnlyMemory<ushort>.Empty,versions)
            .Where(e=>e.Species==original.Species && e.Generation==original.Format && !e.IsEgg).Take(64))
        {
            var trainer=new SimpleTrainerInfo(enc.Version){OT=original.OriginalTrainerName,
                TID16=original.TID16,Language=original.Language};
            var fresh=enc.ConvertToPKM(trainer,EncounterCriteria.Unrestricted);
            if(fresh.GetType()!=original.GetType() || fresh.Species!=original.Species || fresh.IsEgg)continue;
            fresh.ResetPartyStats();
            yield return fresh;
        }
    }

    public RepairResult PreviewRepair(string format,byte[] bytes,Repair operation)
    {
        var before=CheckLegality(format,bytes);
        RepairResult Stop(string text,RepairOutcome outcome=RepairOutcome.Failure)=>new(outcome,text,before,before,[]);
        if(before.Status==LegalityStatus.Unavailable)return Stop(before.FirstIssue);
        try
        {
            var original=Decode(format,bytes.ToArray());
            if(original is PK3 or PK4 or PK5 or PK6 or PK7 && (original.IsEgg || Linked(original)))return Stop("Eggs, fused Kyurem and Pokémon with Mail or seals are read-only.");
            RepairResult? Evaluate(PKM candidate)
            {
                if(candidate.CurrentLevel!=original.CurrentLevel)candidate.ResetPartyStats();
                var data=Encode(format,candidate,bytes.Length);
                if(data.AsSpan().SequenceEqual(bytes))return null;
                var roundTrip=Decode(format,data);
                if(roundTrip.Species!=original.Species || !Encode(format,roundTrip,bytes.Length).AsSpan().SequenceEqual(data))
                    throw new InvalidDataException();
                if(operation==Repair.Moves && new LegalityAnalysis(roundTrip.Clone()).Info.Moves.Any(m=>!m.Valid))
                    throw new InvalidDataException("Invalid suggested moves.");
                var after=Recheck(format,data);
                if(after.Status==LegalityStatus.Unavailable)throw new InvalidDataException();
                var changes=Differences(original,roundTrip);
                if(changes.Count==0)return null;
                var outcome=after.Status==LegalityStatus.Legal?RepairOutcome.Success:RepairOutcome.Partial;
                return new(outcome,after.Status switch {
                    LegalityStatus.Legal=>"All checks passed.",
                    LegalityStatus.Fishy=>"Only advisory notes remain.",
                    _=>"Some checks still need attention."
                },
                    before,after,changes,data,Observe(roundTrip));
            }

            if(operation is Repair.Moves or Repair.Met)
            {
                var clone=original.Clone();
                if(operation==Repair.Moves)clone.SetMoveset();
                else if(!SuggestMet(clone))return Stop("No met suggestion. No compatible encounter was found.");
                var proposed=Evaluate(clone);
                if(proposed==null)return Stop("No field changes suggested.",RepairOutcome.NoChanges);
                if(proposed.After.Status==LegalityStatus.Illegal && before.Status!=LegalityStatus.Illegal)
                    return Stop("The suggestion would introduce an invalid result.");
                return proposed;
            }

            if(before.Status==LegalityStatus.Legal)return Stop("Already passes the checks.",RepairOutcome.NoChanges);
            if(operation==Repair.Rebuild)
            {
                foreach(var fresh in RebuildCandidates(original))
                    if(Evaluate(fresh) is {Outcome:RepairOutcome.Success} result)return result;
                return Stop("No verified same-species encounter rebuild was found.");
            }
            if(operation!=Repair.Preserve)return Stop("Unknown operation.");
            static (int Errors,int Total) Score(LegalityResult r)=>
                (r.Issues.Count(i=>i.Status==LegalityStatus.Illegal),r.Issues.Count);
            RepairResult? choice=null;
            void Consider(PKM candidate)
            {
                var result=Evaluate(candidate);
                if(result==null || Score(result.After).CompareTo(Score(before))>=0)return;
                if(choice==null || (Score(result.After),result.Changes.Count)
                    .CompareTo((Score(choice.After),choice.Changes.Count))<0)choice=result;
            }
            foreach(var met in new[]{false,true})
            {
                var clone=original.Clone();
                if(met)
                {
                    if(!SuggestMet(clone))continue;
                    Consider(clone);
                }
                var checks=new LegalityAnalysis(clone.Clone()).Info.Moves;
                if(checks.All(m=>m.Valid))continue;
                var suggested=clone.Clone();
                suggested.SetMoveset();
                // Keep valid slots and their remaining PP whenever a smaller repair works.
                var valid=clone.Moves.Where((_,i)=>checks[i].Valid).ToHashSet();
                var available=new Queue<ushort>(suggested.Moves.Where(m=>m!=0 && !valid.Contains(m)));
                for(int i=0;i<4;i++)
                    if(!checks[i].Valid)clone.SetMove(i,available.TryDequeue(out var m)?m:(ushort)0);
                Consider(clone);
                if(choice?.After.Status==LegalityStatus.Legal)return choice;
                Consider(suggested);
                if(choice?.After.Status==LegalityStatus.Legal)return choice;
            }
            return choice??Stop("No improvement found while preserving the existing encounter.");
        }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            return Stop("PKHeX could not create a verified preview for this record.");
        }
    }
}
