using System.Reflection;
using System.Text.Json;
using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : IUniversalCodec
{
    static readonly Dictionary<string,GameVersion> UniversalGames=new(){
        ["Red"]=GameVersion.RD,["Blue"]=GameVersion.BU,["Yellow"]=GameVersion.YW,
        ["Gold"]=GameVersion.GD,["Silver"]=GameVersion.SI,["Crystal"]=GameVersion.C,
        ["Ruby"]=GameVersion.R,["Sapphire"]=GameVersion.S,["Emerald"]=GameVersion.E,
        ["FireRed"]=GameVersion.FR,["LeafGreen"]=GameVersion.LG,["Diamond"]=GameVersion.D,["Pearl"]=GameVersion.P,
        ["Platinum"]=GameVersion.Pt,["HeartGold"]=GameVersion.HG,["SoulSilver"]=GameVersion.SS,
        ["Black"]=GameVersion.B,["White"]=GameVersion.W,["Black 2"]=GameVersion.B2,["White 2"]=GameVersion.W2,
        ["X"]=GameVersion.X,["Y"]=GameVersion.Y,["Omega Ruby"]=GameVersion.OR,["Alpha Sapphire"]=GameVersion.AS,
        ["Sun"]=GameVersion.SN,["Moon"]=GameVersion.MN,["Ultra Sun"]=GameVersion.US,["Ultra Moon"]=GameVersion.UM};

    static bool Scalar(Type type)=>type.IsPrimitive || type.IsEnum || type==typeof(string) ||
        type==typeof(DateOnly) || type==typeof(DateOnly?);
    static Dictionary<string,UniversalValue> UniversalSnapshot(PKM p)
    {
        var values=new Dictionary<string,UniversalValue>(StringComparer.Ordinal);
        foreach(var property in p.GetType().GetProperties().OrderBy(v=>v.Name,StringComparer.Ordinal)){
            if(!property.CanRead || property.GetIndexParameters().Length!=0 || !Scalar(property.PropertyType))continue;
            try{values[property.Name]=UniversalValue.Of(property.GetValue(p));}
            catch(TargetInvocationException ex) when(ex.InnerException is NotSupportedException or NotImplementedException){ }
        }
        values["raw.originalTrainer"]=UniversalValue.Of(Convert.ToHexString(p.OriginalTrainerTrash));
        values["raw.nickname"]=UniversalValue.Of(Convert.ToHexString(p.NicknameTrash));
        if(p.Format<6)values["EncryptionConstant"]=UniversalValue.Missing();
        if(p.Format<=2)
            foreach(var name in new[]{"SID16","PID","ID32","Nature","Ability","AbilityNumber","EncryptionConstant","Version","Language"})
                values[name]=UniversalValue.Missing();
        if(p.Format==1)
            foreach(var name in new[]{"Gender","MetLocation","MetLevel","CurrentFriendship","OriginalTrainerFriendship","HeldItem"})
                values[name]=UniversalValue.Missing();
        return values;
    }
    static bool SameValue(UniversalValue a,UniversalValue b)=>
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(a),JsonSerializer.SerializeToElement(b));
    internal static string GameName(GameVersion version)=>UniversalGames.FirstOrDefault(p=>p.Value==version).Key??"an unrecorded game";
    static string AbilityName(int ability)=>ability>0?GameInfo.GetStrings("en").Ability.ElementAtOrDefault(ability)??"an unsupported ability":"no stored ability";

    static void UniversalPersonality(PKM target,PKM source,int generation,string seed)
    {
        bool keepAbility=generation<=5 && source.Ability>0 && Enumerable.Range(0,2)
            .Any(i=>target.PersonalInfo.GetAbilityAtIndex(i)==source.Ability);
        int AbilitySlot()=>target is PK5 fifth?fifth.PIDAbility:(int)(target.PID&1);
        bool Fits()=>target.IsShiny==source.IsShiny && (source.Format==1 || target.Gender==source.Gender) &&
            (source.Format<=2 || generation>4 || target.Nature==source.Nature) &&
            (source.Species!=201 || target.Form==source.Form) &&
            (generation>5 || EntityGender.GetFromPIDAndRatio(target.PID,target.PersonalInfo.Gender)==target.Gender) &&
            (!keepAbility || target.PersonalInfo.GetAbilityAtIndex(AbilitySlot())==source.Ability);
        if(Fits())return;
        uint start=System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(Convert.FromHexString(seed));
        for(uint n=0;n<131072;n++){
            uint pid=unchecked(start+n*0x9E3779B9u);
            if(source.IsShiny){
                uint low=pid&65535;
                uint high=(uint)(target.TID16^target.SID16) ^ low ^ (n%(generation<6?8u:16u));
                pid=(high<<16)|low;
            }
            if(generation<=4 && source.Format>=3 && pid%25!=(uint)source.Nature ||
                generation<=5 && source.Format>=2 && EntityGender.GetFromPIDAndRatio(pid,target.PersonalInfo.Gender)!=source.Gender)continue;
            target.PID=pid;
            if(target is not PK3)target.Gender=source.Format==1?
                EntityGender.GetFromPIDAndRatio(pid,target.PersonalInfo.Gender):source.Gender;
            if(Fits())return;
        }
        throw new InvalidDataException("Dexarium could not find a personality that keeps this Pokémon's color, gender and nature together. No trainer identity was changed.");
    }

    static void UniversalTraining(PKM source,PKM target,int generation)
    {
        int[] iv=[source.IV_HP,source.IV_ATK,source.IV_DEF,source.IV_SPE,source.IV_SPA,source.IV_SPD];
        int[] ev=[source.EV_HP,source.EV_ATK,source.EV_DEF,source.EV_SPE,source.EV_SPA,source.EV_SPD];
        if(generation>=3){
            if(source.Format<=2){
                iv=iv.Select(v=>2*v+1).ToArray();
                ev=ev.Select(v=>Math.Min(252,4*((int)Math.Ceiling(Math.Sqrt(v))/4))).ToArray();
            }
            int cap=generation>=6?252:255;
            ev=ev.Select(v=>Math.Min(cap,v)).ToArray();
            int total=ev.Sum();
            if(total>510)ev=ev.Select(v=>4*(v*510/total/4)).ToArray();
            (target.IV_HP,target.IV_ATK,target.IV_DEF,target.IV_SPE,target.IV_SPA,target.IV_SPD)=(iv[0],iv[1],iv[2],iv[3],iv[4],iv[5]);
            (target.EV_HP,target.EV_ATK,target.EV_DEF,target.EV_SPE,target.EV_SPA,target.EV_SPD)=(ev[0],ev[1],ev[2],ev[3],ev[4],ev[5]);
        }else if(source.Format>=3){
            (target.IV_ATK,target.IV_DEF,target.IV_SPE,target.IV_SPA)=(iv[1]/2,iv[2]/2,iv[3]/2,Math.Min(iv[4],iv[5])/2);
            int ToExperience(int value)=>Math.Min(65535,(value+3)/4*((value+3)/4)*16);
            (target.EV_HP,target.EV_ATK,target.EV_DEF,target.EV_SPE,target.EV_SPA)=(ToExperience(ev[0]),ToExperience(ev[1]),
                ToExperience(ev[2]),ToExperience(ev[3]),ToExperience(Math.Min(ev[4],ev[5])));
            var choices=new Dictionary<string,int>{{"shiny",source.IsShiny?1:0}};
            if(generation==2)choices.Add("gender",source.Gender);
            if(source.Species==201)choices.Add("form",source.Form);
            try{ResolveDVs(target,choices);}
            catch(ArgumentException ex){throw new InvalidDataException("The older game's shared talent values cannot keep this Pokémon's color, gender and form together. No compromise was selected. Cancel or explicitly edit those traits before trying again.",ex);}
        }else{
            (target.IV_ATK,target.IV_DEF,target.IV_SPE,target.IV_SPA)=(source.IV_ATK,source.IV_DEF,source.IV_SPE,source.IV_SPA);
            (target.EV_HP,target.EV_ATK,target.EV_DEF,target.EV_SPE,target.EV_SPA)=(source.EV_HP,source.EV_ATK,source.EV_DEF,source.EV_SPE,source.EV_SPA);
        }
    }

    UniversalPayload PrepareUniversalCore(CollectionData graph,Guid sourceId,Metadata destination,byte[] working,bool party,
        IReadOnlyDictionary<string,string>? decisions,UniversalItemPlan itemPlan)
    {
        var rep=graph.Representations.Single(r=>r.Id==sourceId);
        var original=graph.Representations.Single(r=>r.PokemonId==rep.PokemonId && r.Kind=="Original");
        for(var cursor=rep;cursor!=null;cursor=cursor.ParentId is Guid parentId?graph.Representations.Single(r=>r.Id==parentId):null)
            if(UniversalPreservation.Read(cursor) is {} priorRecord &&
                (priorRecord.Policy!=UniversalPreservation.Policy || priorRecord.From.AdapterVersion!=1 || priorRecord.To.AdapterVersion!=1 ||
                 priorRecord.Engine!=typeof(PKM).Assembly.GetName().Version!.ToString()))
                throw new InvalidDataException("This Pokémon has a preservation policy that this converter cannot execute. Keep the archive and use a compatible policy; no automatic upgrade has been applied.");
        if(Digest.Hash(graph.Binaries[rep.Sha256])!=rep.Sha256 || Digest.Hash(graph.Binaries[original.Sha256])!=original.Sha256)
            throw new InvalidDataException("The source bytes failed their preservation check. No conversion can proceed.");
        if(rep.Format.Generation is not (>=1 and <=7))throw new InvalidDataException("There is no implemented Universal adapter for this source format.");
        if(destination.Game==null){
            var labels=Registry.Default.Games.Where(g=>g.Format==destination.Format && g.Region=="INT").Select(g=>g.Game).Distinct().ToArray();
            if(labels.Length==1)destination=destination with {Game=labels[0]};
        }
        if(!UniversalGames.TryGetValue(destination.Game??"",out var game))
            throw new InvalidDataException("Label the destination with its exact supported game before using Universal Transfer.");
        var source=Decode(rep.Format.Id,graph.Binaries[rep.Sha256].ToArray());
        var root=Decode(original.Format.Id,graph.Binaries[original.Sha256].ToArray());
        var sourceObservation=Observe(source);
        if(rep.Attributes.Species!=sourceObservation.Species || rep.Attributes.TrainerId!=null && rep.Attributes.TrainerId!=sourceObservation.TrainerId ||
            rep.Attributes.Trainer!=null && rep.Attributes.Trainer!=sourceObservation.Trainer || rep.Attributes.Nickname!=null && rep.Attributes.Nickname!=sourceObservation.Nickname ||
            rep.Attributes.Shiny!=null && rep.Attributes.Shiny!=sourceObservation.Shiny || rep.Attributes.Moves!=null && !rep.Attributes.Moves.SequenceEqual(sourceObservation.Moves??[]))
            throw new InvalidDataException("The displayed Pokémon details disagree with its preserved bytes. The conversion is blocked so you cannot approve a misleading preview.");
        if(source.Format!=rep.Format.Generation || root.Format!=original.Format.Generation)
            throw new InvalidDataException("The stored format and the original bytes disagree. Nothing has been changed.");
        if(Analyze(working.ToArray()).Format!=destination.Format)
            throw new InvalidDataException("The destination save structure does not match its recorded game context.");
        if(!SaveUtil.TryGetSaveFile(working.ToArray(),out var save) || save.Generation is <1 or >7 ||
            !Registry.Default.Games.Any(g=>g.Game==destination.Game && g.Format==destination.Format && g.Generation==save.Generation))
            throw new InvalidDataException("The selected game does not match a supported destination save.");
        int generation=save.Generation;
        string format=generation switch {1=>party?"gb-rb-int-party-v1":"gb-rb-int-box-v1",2=>party?"gb2-int-party":"gb2-int-box",3=>party?"gba-party":"gba-box",4=>party?"ds-party":"ds-box",
            5=>party?"ds5-party":"ds5-box",6=>party?"3ds-party":"3ds-box",_=>party?"3ds7-party":"3ds7-box"};
        var from=new UniversalContext("dexarium/"+rep.Format.Id,1,rep.Format.Id,rep.Format.Game,rep.Format.Generation);
        var to=new UniversalContext("dexarium/"+destination.Game,1,format,destination.Game,generation){Additional=new(){
            ["saveOwner"]=JsonSerializer.SerializeToElement(new{Name=save.OT,Tid=save.TID16,Sid=generation<3?(ushort?)null:save.SID16})}};
        if(source.IsEgg || Linked(source) || source is PK3 third && ThirdMail(third) || source is PK2 && Mail(source.HeldItem))
            throw new InvalidDataException("Hatch this Egg or remove its Mail, seals or fusion link in game before converting it.");
        if(source.Species>save.MaxSpeciesID || !save.Personal.IsPresentInGame(source.Species,source.Form) ||
            FormInfo.IsBattleOnlyForm(source.Species,source.Form,(byte)generation))
            throw new InvalidDataException("This species or form does not exist as a stored Pokémon in the destination game. Dexarium will not replace it with a different form.");
        if(generation==3 && party && source.Species==386)
            throw new InvalidDataException("Deoxys has game-specific party stats. Choose PC storage so Dexarium does not substitute a different battle form.");

        PKM target=generation switch {1=>new PK1(),2=>new PK2(),3=>new PK3(),4=>new PK4(),5=>new PK5(),6=>new PK6(),_=>new PK7()};
        PKM projection=source;
        bool recovered=false,generatedSid=false;
        var before=UniversalSnapshot(source);
        bool restoring=false;
        var questions=new List<UniversalDecision>();
        PokemonRepresentation? ancestor=rep;
        while(ancestor!=null){
            if(ancestor.Format.Generation==generation){target=Decode(ancestor.Format.Id,graph.Binaries[ancestor.Sha256].ToArray());restoring=true;break;}
            ancestor=ancestor.ParentId is Guid id?graph.Representations.Single(r=>r.Id==id):null;
        }
        if(!restoring && source.Format<=2){
            bool edited=false;
            for(var cursor=rep;cursor!=null;cursor=cursor.ParentId is Guid id?graph.Representations.Single(r=>r.Id==id):null){
                if(cursor.Format.Generation>=3){
                    if(edited)throw new InvalidDataException("This older record was edited after a richer version was preserved. Return to that previously stored generation and resolve the edits first, then choose the new destination. Nothing has been overwritten.");
                    projection=Decode(cursor.Format.Id,graph.Binaries[cursor.Sha256].ToArray());
                    if(projection.Species!=source.Species || projection.TID16!=source.TID16 || projection.OriginalTrainerName!=source.OriginalTrainerName)
                        throw new InvalidDataException("The older record's identity differs from its preserved richer version. Resolve that identity explicitly before recovering fields.");
                    recovered=true;
                    to=to with {Additional=new(to.Additional!){["recoveredRepresentation"]=JsonSerializer.SerializeToElement(new{cursor.Id,cursor.Sha256})}};
                    break;
                }
                edited|=cursor.Kind=="Edited";
            }
        }
        if(restoring && ancestor!.Id!=rep.Id){
            // The nearest converted ancestor supplies the projected baseline. Only
            // observed edits since that projection may override remembered values.
            var chain=new List<PokemonRepresentation>();var cursor=rep;
            while(cursor.Id!=ancestor.Id){chain.Add(cursor);cursor=graph.Representations.Single(r=>r.Id==cursor.ParentId);}
            var projected=chain.FirstOrDefault(r=>r.Kind=="Converted" && UniversalPreservation.HasRecord(r));
            if(projected==null)throw new InvalidDataException("This earlier representation has no verified Universal preservation record. Exact restoration is unavailable.");
            var record=UniversalPreservation.Read(projected)!;
            if(record.Policy!=UniversalPreservation.Policy)throw new InvalidDataException("This preservation policy needs a compatible converter. Your original bytes remain safe.");
            var baseline=UniversalSnapshot(Decode(projected.Format.Id,graph.Binaries[projected.Sha256].ToArray()));
            var remembered=UniversalSnapshot(target);
            var changed=before.Where(pair=>!baseline.TryGetValue(pair.Key,out var old) || !SameValue(old,pair.Value))
                .ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
            // Carry edit intent through additional conversion hops, even when an
            // intervening format could not store the edited field at all.
            foreach(var edited in chain.AsEnumerable().Reverse().Where(r=>r.Kind=="Edited")){
                var prior=graph.Representations.Single(r=>r.Id==edited.ParentId);
                if(prior.Format!=edited.Format)throw new InvalidDataException("An edited representation changed format without a conversion record. Automatic restoration is unavailable.");
                var replay=Decode(prior.Format.Id,graph.Binaries[prior.Sha256].ToArray());
                var priorValues=UniversalSnapshot(replay);
                var editedEntity=Decode(edited.Format.Id,graph.Binaries[edited.Sha256].ToArray());
                var editedValues=UniversalSnapshot(editedEntity);
                var normalized=target.Clone();normalized.Species=editedEntity.Species;
                UniversalTraining(editedEntity,normalized,generation);
                var normalizedValues=UniversalSnapshot(normalized);
                foreach(var pair in editedValues){
                    if(priorValues.TryGetValue(pair.Key,out var old) && SameValue(old,pair.Value))continue;
                    changed[pair.Key]=(pair.Key.StartsWith("IV_",StringComparison.Ordinal) || pair.Key.StartsWith("EV_",StringComparison.Ordinal)) &&
                        normalizedValues.TryGetValue(pair.Key,out var mapped)?mapped:pair.Value;
                    if(pair.Key is "Checksum" or "Sanity" or "Valid" or "CurrentLevel" or "ID32" or "DisplayTID" or "DisplaySID" or "TID7" or "SID7" || !pair.Value.Present)continue;
                    var property=replay.GetType().GetProperty(pair.Key);
                    if(property?.CanWrite!=true || !Scalar(property.PropertyType))continue;
                    try{property.SetValue(replay,pair.Value.Value?.Deserialize(property.PropertyType));}
                    catch(TargetInvocationException){ }
                }
                if(!Encode(prior.Format.Id,replay,graph.Binaries[prior.Sha256].Length).AsSpan().SequenceEqual(graph.Binaries[edited.Sha256]))
                    throw new InvalidDataException("An intermediate edit changed data that this adapter cannot fully explain. Dexarium has kept both versions, but will not restore over an unrecognized change. Undo that edit or keep the current version until a compatible adapter is available.");
            }
            var edits=new List<(PropertyInfo Property,UniversalValue Value,string Key)>();
            foreach(var (key,value) in changed){
                var property=target.GetType().GetProperty(key);
                if(key is "HeldItem" or "Species" or "Checksum" or "Sanity" or "Valid" or "CurrentLevel" or "ID32" or "DisplayTID" or "DisplaySID" or "TID7" or "SID7" ||
                    property?.CanWrite!=true || !Scalar(property.PropertyType) || !value.Present)continue;
                if(remembered.TryGetValue(key,out var earlier) && SameValue(earlier,value))continue;
                questions.Add(new(key,earlier??UniversalValue.Missing(),value));
                edits.Add((property,value,key));
            }
            if(questions.Any(q=>decisions?.GetValueOrDefault(q.Key) is not ("current" or "earlier")))
                throw new UniversalChoicesRequired(questions.ToArray());
            foreach(var edit in edits){
                if(decisions![edit.Key]=="earlier")continue;
                try{edit.Property.SetValue(target,edit.Value.Value?.Deserialize(edit.Property.PropertyType));}
                catch(Exception ex) when(ex is TargetInvocationException or ArgumentException){
                    throw new InvalidDataException("An intermediate edit cannot be represented safely in the earlier game. No restoration has been applied.",ex);}
                var observed=UniversalSnapshot(target).GetValueOrDefault(edit.Key)??UniversalValue.Missing();
                if(!SameValue(observed,edit.Value))throw new InvalidDataException(
                    "The earlier format cannot keep one of the selected current values. Choose its earlier value explicitly or cancel; your current version remains archived.");
            }
        }
        else if(!restoring)projection.TransferPropertiesWithReflection(target);
        // Custody, never historical raw bytes, authorizes item restoration.
        // PK1's catch-rate byte is deliberately not assigned through HeldItem.
        if(generation>=2)target.HeldItem=itemPlan.DestinationValue;
        bool relearnAdapted=generation>=6 && target.RelearnMoves.Any(m=>m>save.MaxMoveID || MoveInfo.IsMoveZ(m));
        if(relearnAdapted){
            var relearn=target.RelearnMoves.Where(m=>m!=0 && m<=save.MaxMoveID && !MoveInfo.IsMoveZ(m)).ToList();
            while(relearn.Count<4)relearn.Add(0);
            (target.RelearnMove1,target.RelearnMove2,target.RelearnMove3,target.RelearnMove4)=(relearn[0],relearn[1],relearn[2],relearn[3]);
        }

        // Never retain a truncated origin value or invent a plausible encounter.
        bool synthetic=generation>=3 && !restoring && (projection.Format<=2 || target.Version!=projection.Version ||
            projection.Generation<1 || projection.Generation>generation || target.MetLocation!=projection.MetLocation || target.MetLevel!=projection.MetLevel);
        if(synthetic){target.Version=game;target.MetLocation=generation==3?(ushort)255:(ushort)0;target.MetLevel=source.CurrentLevel;}
        bool clearCaught=generation==2 && projection.Format>2 && !restoring;
        if(clearCaught)((PK2)target).CaughtData=0;
        if(generation>=3 && !restoring && target.Version!=projection.Version && !synthetic)throw new InvalidDataException("The origin game cannot be encoded safely.");
        if(target is PK3 k){k.FlagHasSpecies=true;k.FlagIsBadEgg=false;}
        target.Species=source.Species;
        string seed=UniversalPreservation.Seed(rep.PokemonId,original.Sha256,rep.Sha256,to);
        if(!restoring){
            UniversalTraining(projection,target,generation);
            if(source.Format<=2 && generation>=3){
                generatedSid=projection.Format<=2;
                target.SID16=generatedSid?System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(Convert.FromHexString(seed)):projection.SID16;
                if(generation>=5 && !recovered)target.Nature=(Nature)(Convert.FromHexString(seed)[2]%25);
            }
            // The generic PKHeX property copier is not an identity/encoding policy.
            // Reapply these separately and verify their readback before approval.
            target.Nickname=source.Nickname;
            target.OriginalTrainerName=source.OriginalTrainerName;
            target.TID16=source.TID16;
            if(generation>=3)target.Language=projection.Format<=2?2:projection.Language;
        }
        if(!restoring && generation<=2)target.Stat_Level=target.CurrentLevel;
        if(target is PK1 one && !restoring){one.Stat_LevelBox=one.CurrentLevel;one.Type1=one.PersonalInfo.Type1;one.Type2=one.PersonalInfo.Type2;one.CatchRate=one.PersonalInfo.CatchRate;}
        bool Accepted(string key,bool equal)=>equal || restoring && decisions?.GetValueOrDefault(key)=="earlier";
        int expectedLanguage=projection.Format<=2?2:projection.Language;
        bool languageAccepted=restoring && source.Format<=2 || Accepted("Language",target.Language==expectedLanguage);
        if(target.Form!=source.Form && !(generation==3 && source.Species==201 && !restoring) || !Accepted("TID16",target.TID16==source.TID16) || generation>=3 && source.Format>=3 && !Accepted("SID16",target.SID16==source.SID16) ||
            !Accepted("OriginalTrainerName",target.OriginalTrainerName==source.OriginalTrainerName) || !Accepted("Nickname",target.Nickname==source.Nickname) || generation>=3 && !languageAccepted)
            throw new InvalidDataException("The destination cannot preserve this Pokémon's identity, form or name encoding without another decision. No conversion was applied.");
        if(generation>=3 && !restoring)UniversalPersonality(target,projection,generation,seed);
        if(source.Form!=0){
            var strings=GameInfo.GetStrings("en");
            string? sourceForm=FormConverter.GetFormList(source.Species,strings.types,strings.forms,source.Context).ElementAtOrDefault(source.Form);
            string? targetForm=FormConverter.GetFormList(target.Species,strings.types,strings.forms,target.Context).ElementAtOrDefault(target.Form);
            if(string.IsNullOrWhiteSpace(sourceForm) || sourceForm!=targetForm)
                throw new InvalidDataException("These games give this form number different meanings, or its identity is unverified. Dexarium will not substitute a visually different form.");
        }
        if(generation>=3 && !restoring){
            if(generation<=4)target.RefreshAbility((int)(target.PID&1));
            else{
                int preferred=projection.AbilityNumber==4?2:projection.AbilityNumber==2?1:0;
                int index=target.PersonalInfo.GetAbilityAtIndex(preferred)==projection.Ability?preferred:
                    Enumerable.Range(0,target.PersonalInfo.AbilityCount).FirstOrDefault(i=>projection.Ability>0 && target.PersonalInfo.GetAbilityAtIndex(i)==projection.Ability);
                if(target is PK5 fifth && index!=2)index=fifth.PIDAbility;
                target.RefreshAbility(index);
            }
        }
        // Read intended IDs from the untruncated source, or from the remembered
        // destination on restoration. Old formats cannot store modern move IDs.
        var intended=restoring?target.Moves:source.Moves;
        var pp=PPValues(restoring?target:source);var boosts=Boosts(restoring?target:source);
        var moveReview=UniversalMoveLearning.Review(target,game,save.MaxMoveID,intended,pp,boosts,decisions,restoring?target.Context:source.Context,restoring?target:source);
        if(moveReview.Any(m=>!m.Resolved))throw new UniversalMovesRequired(moveReview);
        bool movesSelected=moveReview.Any(m=>m.Choice!=null);
        var selectedMoves=intended.ToArray();
        foreach(var review in moveReview){
            int i=review.Slot-1;
            if(review.Choice==null || review.Choice=="history")continue;
            ushort selected=ushort.Parse(review.Choice,System.Globalization.CultureInfo.InvariantCulture);
            if(selected==selectedMoves[i])continue;
            selectedMoves[i]=selected;
            boosts[i]=0;
            pp[i]=selected==0?0:target.GetMovePP(selected,0);
        }
        // Explicit removal shifts the remaining slots together with their PP.
        if(moveReview.Any(m=>m.Choice=="0")){
            var kept=Enumerable.Range(0,4).Where(i=>selectedMoves[i]!=0).Select(i=>(selectedMoves[i],pp[i],boosts[i])).ToArray();
            selectedMoves=new ushort[4];pp=new int[4];boosts=new int[4];
            for(int i=0;i<kept.Length;i++)(selectedMoves[i],pp[i],boosts[i])=kept[i];
        }
        (target.Move1,target.Move2,target.Move3,target.Move4)=(selectedMoves[0],selectedMoves[1],selectedMoves[2],selectedMoves[3]);
        (target.Move1_PPUps,target.Move2_PPUps,target.Move3_PPUps,target.Move4_PPUps)=(boosts[0],boosts[1],boosts[2],boosts[3]);
        bool ppChanged=false;
        for(int i=0;i<4;i++){
            int maximum=target.GetMove(i)==0?0:target.GetMovePP(target.GetMove(i),boosts[i]);
            if(generation<=2)maximum=Math.Min(63,maximum);
            if(pp[i]<=maximum)continue;
            if(restoring)throw new InvalidDataException("A selected move-use count exceeds this game's limit. Choose the earlier value or cancel; the current value remains preserved.");
            pp[i]=maximum;ppChanged=true;
        }
        (target.Move1_PP,target.Move2_PP,target.Move3_PP,target.Move4_PP)=(pp[0],pp[1],pp[2],pp[3]);
        int length=generation switch {1=>party?67:56,2=>party?71:55,3=>party?100:80,4=>party?236:136,5=>party?220:136,_=>party?260:232};
        bool recalculate=party && (!restoring || graph.Binaries[ancestor!.Sha256].Length!=length || questions.Any(q=>
            decisions![q.Key]=="current" && (q.Key is "EXP" or "Nature" or "PID" or "DV16" || q.Key.StartsWith("IV_",StringComparison.Ordinal) || q.Key.StartsWith("EV_",StringComparison.Ordinal))));
        if(recalculate)target.ResetPartyStats();
        if(generation>=3 && (Training(target).Sum(t=>t.Experience)>510 || Training(target).Any(t=>t.Experience>(generation>=6?252:255))))
            throw new InvalidDataException("The selected training values exceed this game's per-stat or total training limit. Choose a compatible combination or cancel. Dexarium has not reduced your selected edits silently.");
        if(target is PK7 seven)CheckSeventh((SAV7)save,seven,storedItems:true);
        if(target is PK6 six)CheckSixth((SAV6)save,six);
        if(target is PK5 five)CheckFifth((SAV5)save,five);
        if(target is PK4 four)CheckFourthForm((SAV4)save,four);
        byte[] bytes=Encode(format,target,length);
        var check=Decode(format,bytes.ToArray());
        if(generation>=2 && check.HeldItem!=itemPlan.DestinationValue)
            throw new InvalidDataException("The reviewed held item did not survive destination encoding. Nothing has changed.");
        if(!check.Moves.SequenceEqual(selectedMoves) || !PPValues(check).SequenceEqual(pp) || !Boosts(check).SequenceEqual(boosts))
            throw new InvalidDataException("The destination did not retain the reviewed moves and use counts. Nothing has changed.");
        if(check.Species!=source.Species || !Accepted("TID16",check.TID16==source.TID16) || generation>=3 && source.Format>=3 && !Accepted("SID16",check.SID16==source.SID16) ||
            check.IsShiny!=source.IsShiny || generation>=2 && source.Format>=2 && check.Gender!=source.Gender || check.Form!=source.Form ||
            !Accepted("OriginalTrainerName",check.OriginalTrainerName==source.OriginalTrainerName) || !Accepted("Nickname",check.Nickname==source.Nickname) ||
            generation>=3 && !(restoring && source.Format<=2 || Accepted("Language",check.Language==expectedLanguage)))
            throw new InvalidDataException("The encoded Pokémon did not preserve the required identity. Nothing has been changed.");
        var after=UniversalSnapshot(check);
        foreach(var question in questions){
            // The later, explicit move assistant is the final choice for move
            // fields; all earlier choices and raw bytes remain preserved.
            if(movesSelected && question.Key.StartsWith("Move",StringComparison.Ordinal))continue;
            if(relearnAdapted && question.Key.StartsWith("RelearnMove",StringComparison.Ordinal))continue;
            var chosen=decisions![question.Key]=="current"?question.Current:question.Earlier;
            if(!SameValue(after.GetValueOrDefault(question.Key)??UniversalValue.Missing(),chosen))
                throw new InvalidDataException("Some selected values depend on each other and cannot be encoded together. Review the choices or cancel; no Pokémon or save has changed.");
        }
        if(decisions is {Count:>0})to=to with {Additional=new(to.Additional!){["restorationChoices"]=
            JsonSerializer.SerializeToElement(questions.ToDictionary(q=>q.Key,q=>decisions[q.Key]))}};
        if(clearCaught)to=to with {Additional=new(to.Additional!){["syntheticCaughtDataCleared"]=JsonSerializer.SerializeToElement(true)}};
        to=to with {Additional=new(to.Additional!){[UniversalItems.Key]=JsonSerializer.SerializeToElement(itemPlan.Custody)}};
        to=to with {Additional=new(to.Additional!){["moveResolution"]=JsonSerializer.SerializeToElement(new {
            schema=1,game=destination.Game,level=target.CurrentLevel,species=target.Species,form=target.Form,
            reviews=moveReview.Select(m=>new {m.Slot,m.Original,m.Name,m.PP,m.PPUps,m.State,m.Reason,m.Choice,m.Result}),
            finalMoves=selectedMoves,finalPP=pp,finalPPUps=boosts,
            restoration="Original moves, PP, PP Ups, relearn moves and encounter history remain in immutable ancestor bytes. Restoration requires this archive."})}};
        bool Meaningful(UniversalValue value)=>value.Present && value.Value is {} json && (json.ValueKind switch {
            JsonValueKind.Null or JsonValueKind.False=>false,JsonValueKind.Number=>!json.TryGetDecimal(out var number) || number!=0,
            JsonValueKind.String=>!string.IsNullOrEmpty(json.GetString()),_=>true});
        bool KeepField(UniversalField field)=>field.Key.StartsWith("raw.",StringComparison.Ordinal) ||
            field.Key is "PID" or "SID16" or "TID16" or "Nature" or "Ability" or "AbilityNumber" or "Language" or "Version" or "MetLocation" or "MetLevel" or "EncryptionConstant" or "Gender" ||
            ((source.GetType().GetProperty(field.Key)?.CanWrite==true || check.GetType().GetProperty(field.Key)?.CanWrite==true) &&
                (Meaningful(field.Before) || Meaningful(field.After)));
        var richValues=UniversalSnapshot(projection);
        var fields=before.Keys.Union(after.Keys).Order(StringComparer.Ordinal).Select(key=>new UniversalField(key,
            before.GetValueOrDefault(key)??UniversalValue.Missing(),after.GetValueOrDefault(key)??UniversalValue.Missing(),
            questions.Any(q=>q.Key==key)?"UserSelected":restoring?"Source":
                recovered && richValues.TryGetValue(key,out var richValue) && after.TryGetValue(key,out var resultValue) && SameValue(richValue,resultValue)?"Source":
                !before.TryGetValue(key,out var priorValue) || !priorValue.Present ||
                synthetic && key is "Version" or "MetLocation" or "MetLevel" || clearCaught && key is "MetLocation" or "MetLevel" or "CaughtData" or "MetTimeOfDay" or "OriginalTrainerGender" ||
                key=="PID" && target.PID!=source.PID?"Generated":"UserSelected",
            "This value is represented differently in the destination. The source bytes and this exact value remain in Dexarium."))
            .Where(f=>!SameValue(f.Before,f.After) && KeepField(f)).ToArray();
        string location=generation<3?"not recorded":GameInfo.GetStrings("en").GetLocationNames((byte)generation,game,0).ToArray().ElementAtOrDefault(target.MetLocation)??"unrecorded";
        string originalLocation=root.Format<3?"not fully recorded by this source format":
            GameInfo.GetStrings("en").GetLocationNames((byte)root.Format,root.Version,0).ToArray().ElementAtOrDefault(root.MetLocation)??"a location whose name is unavailable";
        var trainingBefore=Training(source);var trainingAfter=Training(check);
        string trainingChanges=string.Join(", ",trainingBefore.Zip(trainingAfter).Where(pair=>pair.First!=pair.Second)
            .Select(pair=>$"{pair.First.Stat}: talent {pair.First.DV} → {pair.Second.DV}, training {pair.First.Experience} → {pair.Second.Experience}"));
        var legality=CheckLegality(format,bytes);
        string legalityLabel=legality.Status switch {LegalityStatus.Legal=>"Valid",LegalityStatus.Fishy=>"Valid* (an unusual detail needs review)",
            LegalityStatus.Illegal=>"Illegal (known encounter rules did not match)",_=>"Unavailable (no reliable result)"};
        string explanation="Universal Transfer is a custom conversion, not an official transfer. "+itemPlan.Explanation+" "+
            (relearnAdapted?"Unsupported remembered learning entries are omitted from this game's copy. Their exact original values remain archived for later restoration. ":"")+
            $"Dexarium will keep the original Pokémon and all {fields.Length} changed values in this archive. "+
            (synthetic?$"The true origin is {GameName(root.Version)}, with location \"{originalLocation}\". {destination.Game} cannot store that history. "+
                $"The destination will display {destination.Game} as a synthetic origin and \"{location}\" as its location, with arrival level {source.CurrentLevel}. "+
                "These are compatibility values, not a real capture history or evidence of an event Pokémon. ":"")+
            (target.PID!=source.PID?"To preserve its color, gender and nature, its internal personality number changes. Dexarium remembers the original number exactly. ":"")+
            (generation<=2 || source.Format<=2?"The older games store four shared talent values and five training totals. Dexarium uses a custom, bounded mapping and remembers every original value. Shared Special values use the lower modern value when necessary. Color and gender take priority over the proposed talent spread. ":"")+
            (generatedSid?"The source has no secret trainer ID. A new one is generated for compatibility and is explicitly recorded as generated; it is not part of the Original Trainer's historical identity. ":"")+
            (source.Format<=2 && generation>=3 && !restoring && !recovered?"The source format does not record a language. English is used as an explicit compatibility assumption for this international record; it is not proof of the original game's language. ":"")+
            (source.Format<=2 && generation>=3 && !restoring && !recovered?$"The generated destination nature is {target.Nature}, its ability is {AbilityName(target.Ability)}, and its gender is {(target.Gender==0?"male":target.Gender==1?"female":"genderless")}. Nature and ability were not stored by the older format. ":"")+
            (recovered?"Dexarium recovered richer, previously preserved values, including the recorded secret trainer ID when available. Values that Dexarium generated earlier remain generated, not historical facts. This recovery depends on the archive, not the older Pokémon file alone. ":"")+
            (source.Format==1 && generation==2 && !recovered?$"Generation I does not display gender. In Generation II it is determined by the talent values; this result is {(target.Gender==0?"male":target.Gender==1?"female":"genderless")}. ":"")+
            (source.Format>2 && generation<=2 && !restoring?"This older format cannot store the source game's full origin and encounter details. Incompatible caught-data is left unrecorded rather than mapped to a plausible capture place. The original trainer profile and encounter values remain preserved in Dexarium. ":"")+
            (restoring?"Dexarium is restoring a verified earlier representation. Any edits made since conversion require your field-by-field choices. Both earlier and current bytes remain in the archive. ":"")+
            (movesSelected?"You explicitly reviewed these moves: "+string.Join("; ",moveReview.Where(m=>m.Choice!=null).Select(m=>$"{m.Name} → {m.Result}"))+". Replacements start with no PP Ups and full base PP. Empty slots are compacted with their remaining move-use counts. Original moves, PP, PP Ups and learning history remain in the archive for restoration. ":"")+
            (recalculate?"Party battle stats are recalculated and battle status is cleared; the earlier battle state remains archived. ":
                !party?"PC storage does not carry party-only battle stats. Their earlier values remain in the archive. ":"")+
            (trainingChanges.Length>0?$"Stat changes are {trainingChanges}. Earlier games share Special stats, and modern games limit total training. Every original training value remains remembered. ":"")+
            (ppChanged?"Some moves can be used fewer times in the destination. Their remaining use counts are reduced to that game's maximum; the moves themselves are unchanged and the original counts remain remembered. ":"")+
            (target.Ability!=source.Ability?$"Its ability changes from {AbilityName(source.Ability)} to {AbilityName(target.Ability)} because these formats store abilities differently. The source value remains remembered. ":"")+
            $"The encoded data passed structural checks. PKHeX's official-encounter check reports {legalityLabel}; this cannot prove legitimate acquisition or that the game will load it on hardware. "+
            "The result may fail official Pokémon legality checks. Restoring remembered values requires this Dexarium archive; an exported Pokémon alone does not contain that history. Cancelling leaves the Pokémon and saves unchanged.";
        var trainer=new UniversalTrainer(original.Id,root.OriginalTrainerName,root.TID16,root.Format<=2?null:root.SID16,
            root.Format<=2?$"{root.Context}/international-8bit":$"{root.Context}/language-{root.Language}",Convert.ToHexString(root.OriginalTrainerTrash));
        return new(new(new(format,generation,destination.Game),bytes,Observe(check),explanation),from,to,trainer,fields,
            typeof(PKM).Assembly.GetName().Version!.ToString(),explanation){Decisions=questions.ToArray(),Moves=moveReview};
    }
}
