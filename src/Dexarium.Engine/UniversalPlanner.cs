using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine
{
    public UniversalPayload PrepareUniversal(CollectionData graph,Guid sourceId,Metadata destination,byte[] working,bool party,
        IReadOnlyDictionary<string,string>? decisions=null,Original[]? saves=null)
    {
        var issues=new List<CompatibilityIssue>();
        UniversalMoveReview[] moves=[];UniversalDecision[] questions=[];UniversalItemPlan? item=null;
        UniversalPayload? result=null;
        PKM? moveContext=null;
        void Issue(string key,string title,CompatibilityKind kind,string explanation,bool resolved=true,string? before=null,string? after=null)=>
            issues.Add(new(key,title,kind,explanation,resolved,before,after));
        // Verify evidence before deriving any user-facing suggestions.
        var rep=graph.Representations.Single(r=>r.Id==sourceId);
        if(Digest.Hash(graph.Binaries[rep.Sha256])!=rep.Sha256)throw new InvalidDataException("Source integrity failed. No trustworthy compatibility plan can be produced.");
        var source=Decode(rep.Format.Id,graph.Binaries[rep.Sha256].ToArray());
        if(destination.Game==null){
            var titles=Registry.Default.Games.Where(g=>g.Format==destination.Format && g.Region=="INT").Select(g=>g.Game).Distinct().ToArray();
            if(titles.Length==1)destination=destination with {Game=titles[0]};
        }
        if(!UniversalGames.TryGetValue(destination.Game??"",out var game) || !SaveUtil.TryGetSaveFile(working.ToArray(),out var save))
            throw new InvalidDataException("Choose an exact, supported destination game and readable save.");
        int generation=save.Generation;
        item=PlanItems(graph,rep,source,save,saves);
        Issue("item","Held item",CompatibilityKind.Adaptable,item.Explanation,true,
            source.Format==1?"No held-item field":ItemName(source.HeldItem,source.Format),item.DestinationName);
        if(decisions?.GetValueOrDefault("item.action") is {} action && action!="preserve")
            Issue("item.action","Item action unavailable",CompatibilityKind.Choice,item.Bag.Reason,false);
        if(source.IsEgg)Issue("egg","Egg",CompatibilityKind.Impossible,"This adapter cannot safely convert an Egg. Hatch it in its game first; no data will be discarded.");
        if(Linked(source) || source is PK3 third && ThirdMail(third) || source is PK2 && Mail(source.HeldItem))
            Issue("linked","Mail, seals or linked data",CompatibilityKind.Impossible,"Mail, seals or a fusion link contain additional data this adapter cannot detach safely. Remove the link in game; all other issues are still listed here.");
        bool species=source.Species<=save.MaxSpeciesID && save.Personal.IsPresentInGame(source.Species,source.Form);
        if(!species || FormInfo.IsBattleOnlyForm(source.Species,source.Form,(byte)generation))
            Issue("species","Species and form",CompatibilityKind.Impossible,"This species or stored form is unavailable in the destination. Dexarium cannot substitute a different Pokémon or a visually different form.");
        if(generation==3 && party && source.Species==386)
            Issue("storage","Party storage",CompatibilityKind.Choice,"Deoxys has title-specific party stats. Choose PC storage; no form will be substituted.",false);
        foreach(var move in source.RelearnMoves.Where(m=>m!=0 && (generation<6 || m>save.MaxMoveID || MoveInfo.IsMoveZ(m))).Distinct())
            Issue("relearn."+move,"Remembered learning move",CompatibilityKind.Adaptable,
                $"{GameInfo.GetStrings("en").Move.ElementAtOrDefault(move)??"Unknown move"} is stored as a remembered learning move, not a current battle move. This destination cannot retain that learning entry. It stays in the original archive representation and is omitted from the destination's learning history.");
        var probe=NewUniversalEntity(generation);
        if(species){
            source.TransferPropertiesWithReflection(probe);probe.Species=source.Species;probe.Form=source.Form;
            probe.Nickname=source.Nickname;probe.OriginalTrainerName=source.OriginalTrainerName;
            if(generation>=2)probe.HeldItem=item.DestinationValue;
            if(probe.Nickname!=source.Nickname || probe.OriginalTrainerName!=source.OriginalTrainerName)
                Issue("trainer","Trainer and nickname encoding",CompatibilityKind.Impossible,"The destination cannot represent the exact Original Trainer or nickname. No spelling is silently replaced. The original raw text remains archived.");
            if(source.Form!=0){
                var text=GameInfo.GetStrings("en");
                var a=FormConverter.GetFormList(source.Species,text.types,text.forms,source.Context).ElementAtOrDefault(source.Form);
                var b=FormConverter.GetFormList(source.Species,text.types,text.forms,probe.Context).ElementAtOrDefault(source.Form);
                if(string.IsNullOrWhiteSpace(a) || a!=b)Issue("form.identity","Form identity",CompatibilityKind.Impossible,"This form number has different or unverified meanings in these games. Its identity cannot be safely preserved.");
            }
            try{
                UniversalTraining(source,probe,generation);
                Issue("training","Talents and training",CompatibilityKind.Adaptable,
                    "Older games share Special talents and store training differently. Dexarium uses its documented bounded mapping; color, gender and form take priority. Every original talent and training total remains in the archive for return restoration.");
            }catch(InvalidDataException ex){Issue("traits","Color, gender and shared talents",CompatibilityKind.Impossible,ex.Message);}
            // Inspect form/item coupling and title-specific restrictions now,
            // independently of unresolved current moves. Current moves are
            // reviewed separately below, so they cannot hide these issues.
            var structural=probe.Clone();structural.Move1=structural.Move2=structural.Move3=structural.Move4=0;
            structural.RelearnMove1=structural.RelearnMove2=structural.RelearnMove3=structural.RelearnMove4=0;
            try{
                if(structural is PK7 seven)CheckSeventh((SAV7)save,seven,storedItems:true);
                if(structural is PK6 six)CheckSixth((SAV6)save,six);
                if(structural is PK5 five)CheckFifth((SAV5)save,five);
                if(structural is PK4 four)CheckFourthForm((SAV4)save,four);
            }catch(InvalidDataException ex){Issue("title.fields","Game-specific form, item and stored data",CompatibilityKind.Impossible,ex.Message);}
            // Prefer the remembered target representation for return preflight.
            var remembered=rep;
            while(remembered.Format.Generation!=generation && remembered.ParentId is Guid parent)remembered=graph.Representations.Single(r=>r.Id==parent);
            var learning=remembered.Format.Generation==generation?Decode(remembered.Format.Id,graph.Binaries[remembered.Sha256].ToArray()):probe;
            var intended=remembered.Format.Generation==generation?learning:source;
            moveContext=learning.Clone();
            moves=UniversalMoveLearning.Review(learning,game,save.MaxMoveID,intended.Moves,PPValues(intended),Boosts(intended),decisions,intended.Context,intended);
        }else{
            foreach(var move in source.Moves.Where(m=>m>save.MaxMoveID))Issue("move.absent."+move,"Move unavailable",CompatibilityKind.Choice,
                $"{GameInfo.GetStrings("en").Move.ElementAtOrDefault(move)??"Unknown move"} is absent from this game. Replacement choices require a supported species and form.",false);
        }
        if(generation<3 || source.Format<3)Issue("traits.storage","Gender, color, nature and ability",CompatibilityKind.Adaptable,
            "Generation I does not display gender; Generations I–II have no stored nature or ability. Color and later gender can depend on shared talent values. Unstored traits remain in Dexarium, and any generated destination values are disclosed before approval. They are compatibility values, not historical facts.");
        if(species && generation>=3 && source.Format>=3){
            bool ability=Enumerable.Range(0,probe.PersonalInfo.AbilityCount).Any(i=>probe.PersonalInfo.GetAbilityAtIndex(i)==source.Ability);
            Issue("traits.modern","Nature and ability",CompatibilityKind.Adaptable,
                $"The current nature is {source.Nature}; the current ability is {AbilityName(source.Ability)}. "+
                (ability?"The species has that ability in the destination. ":"This species does not have that ability in the destination; the encoded copy must use an available ability. ")+
                "Older games can tie nature and ability to the same personality number as color and gender. These constraints are checked together. Any change is disclosed in the completed preview; original values stay archived.");
        }
        var original=graph.Representations.Single(r=>r.PokemonId==rep.PokemonId && r.Kind=="Original");
        var root=Decode(original.Format.Id,graph.Binaries[original.Sha256].ToArray());
        bool synthetic=generation>=3 && (source.Format<3 || probe.Version!=source.Version || source.Generation>generation || probe.MetLocation!=source.MetLocation);
        Issue("provenance","Original Trainer and real history",CompatibilityKind.Adaptable,
            "The Original Trainer and original bytes remain separate from the receiving save's owner. Required compatibility values are synthetic, never a real capture or evidence of an event. This custom representation may fail legality checks. Restoration requires this archive; the exported Pokémon alone cannot retain its full history.",true,
            (root.Format<3?original.Format.Game??"Origin not fully stored":GameName(root.Version))+$" · Original Trainer {root.OriginalTrainerName}, ID {root.TID16}",
            generation<3?"Full origin/encounter history is not stored by this game":synthetic?
                $"{destination.Game} · synthetic origin; "+(generation==3?"Fateful Encounter (compatibility label, not a real event)":"unrecorded location")+ $"; arrival level {source.CurrentLevel}":"Origin retained where representable; receiving trainer remains separate");
        try{result=PrepareUniversalCore(graph,sourceId,destination,working,party,decisions,item);moves=result.Moves;questions=result.Decisions;}
        catch(UniversalMovesRequired ex){moves=ex.Moves;}
        catch(UniversalChoicesRequired ex){
            questions=ex.Choices;
            // Show potential conflicts from later edits alongside the earlier/
            // current questions, rather than revealing them only afterwards.
            if(moveContext!=null){
                var pending=moveContext.Clone();var intended=pending.Moves;var pp=PPValues(pending);var ups=Boosts(pending);
                foreach(var question in questions){
                    var value=decisions?.GetValueOrDefault(question.Key)=="earlier"?question.Earlier:question.Current;
                    if(!value.Present || value.Value is not {} json)continue;
                    if(question.Key=="EXP"){pending.EXP=json.GetUInt32();continue;}
                    for(int i=0;i<4;i++){
                        string key="Move"+(i+1);
                        if(question.Key==key)intended[i]=json.GetUInt16();
                        if(question.Key==key+"_PP")pp[i]=json.GetInt32();
                        if(question.Key==key+"_PPUps")ups[i]=json.GetInt32();
                    }
                }
                moves=UniversalMoveLearning.Review(pending,game,save.MaxMoveID,intended,pp,ups,decisions,source.Context);
            }
        }
        catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException){
            if(!issues.Any(i=>i.Explanation==ex.Message))Issue("record","Destination record validation",CompatibilityKind.Impossible,ex.Message);
        }
        foreach(var move in moves.Where(m=>m.State!=UniversalMoveState.Compatible || !m.Resolved))
            Issue(move.Key,move.Name,CompatibilityKind.Choice,move.Reason,move.Resolved,move.Name,move.Result);
        foreach(var question in questions)Issue("restore."+question.Key,"Restore "+question.Key,CompatibilityKind.Choice,
            "This value was edited after conversion. Choose whether to keep the later edit or restore the earlier value. Both versions stay archived.",
            decisions?.GetValueOrDefault(question.Key) is "current" or "earlier");
        if(result!=null)foreach(var group in result.Fields.GroupBy(f=>FieldGroup(f.Key))){
            Issue("fields."+group.Key,group.Key,CompatibilityKind.Adaptable,
                "These values change in the destination; their exact earlier values remain in immutable representations. Review the optional before/after details. Synthetic values require final explicit consent.");
        }
        var plan=new UniversalPlan(issues.ToArray(),moves,questions,item);
        if(result==null || !plan.Ready)throw new UniversalPlanRequired(plan);
        return result with {Plan=plan};
    }

    static string FieldGroup(string key)=>key switch {
        "Nature" or "Ability" or "AbilityNumber"=>"Nature and ability",
        "Version" or "MetLocation" or "MetLevel"=>"Origin and encounter history",
        "PID" or "Gender" or "DV16"=>"Color, gender and personality",
        "TID16" or "SID16" or "OriginalTrainerName" or "Language"=>"Original Trainer",
        _ when key.StartsWith("IV_",StringComparison.Ordinal) || key.StartsWith("EV_",StringComparison.Ordinal)=>"Talents and training",
        _=>"Other destination fields"};
    static PKM NewUniversalEntity(int generation)=>generation switch {
        1=>new PK1(),2=>new PK2(),3=>new PK3(),4=>new PK4(),5=>new PK5(),6=>new PK6(),7=>new PK7(),_=>throw new InvalidDataException("Unsupported Universal generation.")};
}
