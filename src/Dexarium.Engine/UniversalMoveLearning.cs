using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

// This adapter is deliberately offline. Candidate membership comes exclusively
// from the pinned engine; ranking is a presentation preference, not legality.
public static class UniversalMoveLearning
{
    static readonly MoveSourceType[] Sources=[MoveSourceType.LevelUp,MoveSourceType.Machine,MoveSourceType.AllTutors];
    static readonly string[] Methods=["Level-up","TM / HM","Move tutor"];
    static string Name(ushort move)=>GameInfo.GetStrings("en").Move.ElementAtOrDefault(move)??"Unknown move ("+move+")";
    static string Role(ushort move)=>((Move)move) switch {
        Move.Confusion or Move.Psybeam or Move.Psychic or Move.Psyshock=>"psychic attack",
        Move.Recover or Move.Roost or Move.SoftBoiled or Move.MilkDrink or Move.Rest or Move.SlackOff=>"recovery",
        Move.Reflect or Move.LightScreen or Move.AuroraVeil=>"screen",
        Move.ThunderWave or Move.StunSpore or Move.Glare=>"paralysis",
        Move.Toxic or Move.PoisonPowder or Move.PoisonGas=>"poison",
        Move.Hypnosis or Move.SleepPowder or Move.Spore or Move.Sing=>"sleep",
        Move.Teleport or Move.BatonPass or Move.Uturn or Move.VoltSwitch=>"switching",
        _=>""};

    static bool[] Learned(ILearnSource learn,PKM p,ushort species,byte form,byte level,MoveSourceType method,int size,Action? unavailable=null)
    {
        var result=new bool[size];
        if(p.Species!=species || p.Form!=form){p=p.Clone();p.Species=species;p.Form=form;}
        var evo=new EvoCriteria {Species=species,Form=form,LevelMin=1,LevelMax=level};
        try{learn.GetAllMoves(result,p,evo,method);}
        catch(IndexOutOfRangeException) when(method==MoveSourceType.AllTutors && learn is LearnSource4DP or LearnSource4Pt){
            // 26.12.2 has incomplete DP/Pt special-tutor personal arrays. Never
            // infer their compatibility from HGSS's different tutor table.
            Array.Clear(result);unavailable?.Invoke();
            learn.GetAllMoves(result,p,evo,MoveSourceType.TypeTutor|MoveSourceType.EnhancedTutor);
        }
        // Gen I keeps initial encounter moves in personal data rather than its
        // level-up learnset (e.g. Yellow Kadabra's Kinesis).
        if(method==MoveSourceType.LevelUp){
            Span<ushort> initial=stackalloc ushort[4];
            learn.SetEncounterMoves(species,form,1,initial);
            foreach(var move in initial)if(move!=0 && move<size)result[move]=true;
        }
        return result;
    }

    public static UniversalMoveReview[] Review(PKM destination,GameVersion game,int maximum,
        IReadOnlyList<ushort> intended,IReadOnlyList<int> pp,IReadOnlyList<int> boosts,
        IReadOnlyDictionary<string,string>? choices=null,EntityContext? originalContext=null,PKM? evidence=null)
    {
        if(intended.Count!=4 || pp.Count!=4 || boosts.Count!=4)throw new ArgumentException("Four move slots are required.");
        // Queries must use the actual destination game, never a synthetic origin.
        var p=destination.Clone();p.Version=game;
        var learn=GameData.GetLearnSource(game);
        string gameName=PkhexEngine.GameName(game);
        bool verifiedHistory=false;
        if(evidence!=null && evidence.Context==p.Context && evidence.Version==game && evidence.Species==p.Species && evidence.Form==p.Form && evidence.CurrentLevel==p.CurrentLevel)
            try{verifiedHistory=new LegalityAnalysis(evidence.Clone()).Valid;}
            catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or NotSupportedException or IndexOutOfRangeException){ /* Remains unverified. */ }
        int size=GameInfo.GetStrings("en").Move.Count;
        bool unavailableTutors=false;
        var byMethod=Sources.Select(s=>Learned(learn,p,p.Species,p.Form,p.CurrentLevel,s,size,()=>unavailableTutors=true)).ToArray();
        // PKHeX groups certain form-change moves with tutors. Distinguish
        // form-only acquisition without inventing a separate move database.
        var baseForm=p.Form==0?null:Sources.Select(s=>Learned(learn,p,p.Species,0,p.CurrentLevel,s,size)).ToArray();
        var initial=new ushort[4];learn.SetEncounterMoves(p.Species,p.Form,1,initial);
        bool Ordinary(ushort move)=>move<=maximum && move<size && byMethod.Any(list=>list[move]);
        var result=new List<UniversalMoveReview>();
        for(int slot=0;slot<4;slot++){
            ushort move=intended[slot];
            if(move==0)continue;
            string name=Name(move);
            var state=UniversalMoveState.Compatible;
            string reason=$"{name} has an ordinary learning route in {gameName} for this species, form and level.";
            if(move>maximum || move>=size || MoveInfo.IsDummiedMove(p,move)){
                state=UniversalMoveState.Absent;
                reason=$"{name} is not usable in this destination game. Choose another move, explicitly leave this slot empty, or cancel.";
            }else if(!Ordinary(move) && !(verifiedHistory && evidence!.Moves.Contains(move))){
                bool history=learn.GetIsEggMove(p.Species,p.Form,move) || learn.GetInheritMoves(p.Species,p.Form).Contains(move);
                foreach(var pre in EvolutionTree.GetEvolutionTree(p.Context).Reverse.GetPreEvolutions(p.Species,p.Form)){
                    if(history)break;
                    history=Sources.Any(s=>Learned(learn,p,pre.Species,pre.Form,p.CurrentLevel,s,size)[move]);
                }
                // A possible encounter is evidence of a route, never evidence
                // this individual had that encounter or event distribution.
                bool queryFailed=false;
                if(!history)try{
                    history=EncounterMovesetGenerator.GenerateEncounters(p,new ushort[]{move},game)
                        .Any(e=>e.LevelMin<=p.CurrentLevel);
                }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or NotSupportedException or IndexOutOfRangeException){queryFailed=true;}
                if(history || queryFailed || unavailableTutors){
                    state=UniversalMoveState.HistoryRequired;
                    reason=$"{name} is not an ordinary current-stage move at this level in {gameName}. It may depend on an earlier evolution, breeding, a special encounter or an event. Dexarium cannot verify that history for this conversion. Keeping it is an explicit custom choice, not a legality approval.";
                    if(unavailableTutors)reason+=" This PKHeX version cannot read part of this game's tutor data. Tutor compatibility is unavailable; level-up and TM/HM replacements below are still verified.";
                }else{
                    state=UniversalMoveState.NotLearnable;
                    bool later=Sources.Any(s=>Learned(learn,p,p.Species,p.Form,100,s,size)[move]);
                    reason=later?$"{name} is learned at a higher level in {gameName}; this Pokémon is only level {p.CurrentLevel}. Choose a move available now. Dexarium will not raise its level automatically.":
                        $"PKHeX has no supported learning route for {name} for this species and form at this level in {gameName}. This is separate from a move being absent from the game. Choose a verified replacement or cancel; unusual history is not proof of ordinary learnability.";
                }
            }
            if(verifiedHistory && !Ordinary(move) && state==UniversalMoveState.Compatible)
                reason=$"PKHeX verified this move in the preserved {gameName} record's encounter context. This checks game rules, not legitimate acquisition.";
            var choice=choices?.GetValueOrDefault("move."+(slot+1));
            ushort selected=move;
            bool valid=choice=="history"?state==UniversalMoveState.HistoryRequired:
                choice!=null?ushort.TryParse(choice,out selected) && (selected==0 || Ordinary(selected)):state==UniversalMoveState.Compatible;
            // Reject a duplicate introduced by a choice, while retaining exact
            // existing slots for diagnostics until the user resolves them.
            var others=Enumerable.Range(0,4).Where(i=>i!=slot).Select(i=>
                ushort.TryParse(choices?.GetValueOrDefault("move."+(i+1)),out var picked)?picked:intended[i]).Where(m=>m!=0).ToHashSet();
            if(valid && selected!=0 && others.Contains(selected)){
                valid=false;reason+=" A Pokémon cannot keep the same move in two slots. Choose different moves.";
                if(state==UniversalMoveState.Compatible)state=UniversalMoveState.NotLearnable;
            }
            byte originalType=MoveInfo.GetType(move,originalContext??p.Context);
            string role=Role(move);
            var candidates=Enumerable.Range(1,Math.Min(maximum,size-1)).Select(i=>(ushort)i)
                .Where(m=>Ordinary(m) && !others.Contains(m) && !MoveInfo.IsDummiedMove(p,m))
                .Select(m=>{
                    int method=Array.FindIndex(byMethod,b=>b[m]);
                    byte type=MoveInfo.GetType(m,p.Context);
                    int rank=(role.Length>0 && Role(m)==role?100:0)+(type==originalType?40:0)+(3-method)*5;
                    string acquisition=Methods[method];
                    if(method==0){
                        if(learn.GetLearnset(p.Species,p.Form).TryGetLevelLearnMove(m,out var level))acquisition+=$" · level {level}";
                        else acquisition=initial.Contains(m)?"Starting move":"Form-specific move";
                    }
                    if(method==2 && baseForm!=null && !baseForm.Any(list=>list[m]))acquisition="Form-specific move";
                    return new UniversalMoveCandidate(m,Name(m),GameInfo.GetStrings("en").types[type],acquisition,
                        "Verified for this game, species and form at the current level. Availability of a TM/HM or tutor in your playthrough is not checked.",rank);
                }).OrderByDescending(c=>c.Rank).ThenBy(c=>c.Name,StringComparer.Ordinal).ToArray();
            result.Add(new(slot+1,move,name,pp[slot],boosts[slot],state,reason,candidates,choice,
                valid?(selected==0?"Empty slot":choice=="history"?name+" · history unverified":Name(selected)):null,valid));
        }
        // The UI can deliberately empty a slot, but never all occupied slots.
        if(result.Count>0 && result.All(r=>r.Resolved && r.Result=="Empty slot"))
            result=result.Select(r=>r with {Resolved=false,Reason=r.Reason+" Keep at least one usable move."}).ToList();
        return result.ToArray();
    }
}
