using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : ILegalityEngine
{
    static readonly Version EngineVersion=typeof(LegalityAnalysis).Assembly.GetName().Version!;
    readonly Dictionary<(Version,string,string),LegalityResult> legality=new();

    public LegalityResult CheckLegality(string format,byte[] bytes)=>AnalyzeLegality(format,bytes,false);
    public LegalityResult Recheck(string format,byte[] bytes)=>AnalyzeLegality(format,bytes,true);

    LegalityResult AnalyzeLegality(string format,byte[] bytes,bool refresh)
    {
        if(!Seventh(format) && !Sixth(format) && !Fifth(format) && !Fourth(format) && !Third(format) && format is not ("pk1-int" or "gb-rb-int-party-v1" or "gb-rb-int-box-v1" or "gb2-int-party" or "gb2-int-box"))
            return LegalityResult.Unavailable("This Pokémon format is unsupported.");
        if(bytes.Length is 0 or >260)return LegalityResult.Unavailable("Invalid Pokémon data.");
        bytes=bytes.ToArray();
        var key=(EngineVersion,format,Digest.Hash(bytes));
        lock(legality)
        {
            if(!refresh && legality.TryGetValue(key,out var cached))return cached;
            try
            {
                if(format.StartsWith("gb2-") && bytes[0]==0xFD)
                    return LegalityResult.Unavailable("Generation II eggs are not supported.");
                PKM pokemon=Decode(format,bytes);
                var origin=format switch {
                    "gb-rb-int-party-v1" or "gb2-int-party" or "gba-party" or "ds-party" or "ds5-party" or "3ds-party" or "3ds7-party"=>StorageSlotType.Party,
                    "gb-rb-int-box-v1" or "gb2-int-box" or "gba-box" or "ds-box" or "ds5-box" or "3ds-box" or "3ds7-box"=>StorageSlotType.Box,
                    _=>StorageSlotType.None
                };
                var analysis=new LegalityAnalysis(pokemon,origin);
                if(!analysis.Parsed || analysis.Results.Any(r=>r.Result==LegalityCheckResultCode.Error))
                    return LegalityResult.Unavailable("PKHeX could not complete the checks.");
                var context=LegalityLocalizationContext.Create(analysis,"en");
                var issues=new List<LegalityIssue>();
                void Add(Severity severity,string message,string? detail=null)=>issues.Add(new(
                    severity==Severity.Invalid?LegalityStatus.Illegal:LegalityStatus.Fishy,message,detail));
                foreach(var check in analysis.Results.Where(r=>r.Judgement!=Severity.Valid))
                {
                    string? detail=check.Judgement!=Severity.Fishy?null:check.Result switch {
                        LegalityCheckResultCode.LevelEXPThreshold=>
                            $"XP is exactly at the start of level {pokemon.CurrentLevel}. Using a Rare Candy can leave this exact amount.",
                        LegalityCheckResultCode.EffortAllEqual=>
                            "All training values match. This is unusual because battles often increase different stats by different amounts.",
                        LegalityCheckResultCode.IVAllEqual_0=>
                            "The built-in stat values all match. This is a rare combination, but it can occur.",
                        LegalityCheckResultCode.OT_TID0=>
                            "The original Trainer ID is zero. This is an uncommon value.",
                        _=>null
                    };
                    Add(check.Judgement,context.Humanize(check,true),detail);
                }
                // Game Boy entities have no relearn move slots.
                var moves=analysis.Info.Moves;
                for(int i=0;i<moves.Length;i++)
                    if(moves[i].Judgement!=Severity.Valid)
                        Add(moves[i].Judgement,context.FormatMove(moves[i],i+1,pokemon.Context));
                if(!analysis.Valid && !issues.Any(x=>x.Status==LegalityStatus.Illegal))
                    Add(Severity.Invalid,"PKHeX reported an invalid Pokémon.");
                var status=issues.Count==0?LegalityStatus.Legal:issues.Max(x=>x.Status);
                var result=new LegalityResult(status,issues.OrderByDescending(i=>i.Status).ToList().AsReadOnly());
                if(legality.Count>=2048)legality.Clear();
                legality[key]=result;
                return result;
            }
            catch(Exception ex) when(ex is not OutOfMemoryException)
            {
                return LegalityResult.Unavailable("PKHeX could not read or analyze this Pokémon.");
            }
        }
    }
}
