using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Presentation;
using PKHeX.Core;

public partial class UniversalTransferTests
{
    UniversalItemCustody[] CurrentItems(Guid member)=>UniversalItems.Read(UniversalPreservation.Read(
        library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred))!.To);
    static string BagContents(SaveFile save)=>string.Join(";",save.Inventory.Pouches.Select(p=>p.Type+":"+string.Join(",",p.Items.Select(i=>$"{i.Index}/{i.Count}"))));

    [Theory]
    [InlineData(1,false)] [InlineData(2,true)] [InlineData(3,true)] [InlineData(6,true)] [InlineData(7,true)]
    public void UnifiedPlannerRetainsOrPreservesExactItemAcrossIdentifierSystems(int generation,bool retained)
    {
        var source=Import(7,p=>p.HeldItem=234);var destination=Import(generation);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var raw=library.Bank.Binaries[original.Sha256].ToArray();
        var before=File.ReadAllBytes(library.PathName!);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);Assert.NotNull(plan.Plan);
        Assert.Equal(retained,plan.Plan.Item!.DestinationValue>0);
        Assert.False(plan.Plan.Item.Bag.Enabled);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!)); // Cancel has no custody mutation.
        Assert.Throws<InvalidOperationException>(()=>library.Transfer(plan));
        library.Transfer(plan,true);
        var item=Assert.Single(CurrentItems(member));Assert.Equal(234,item.HistoricalValue);
        Assert.Equal(retained?"Attached":"MetadataOnly",item.State);
        var save=library.Current!.Saves.Single(s=>s.Info.Id==destination);
        Assert.True(SaveUtil.TryGetSaveFile(save.WorkingBytes!,out var parsed));
        var inserted=parsed.GetBoxSlotAtIndex(0,(plan.Target.FirstFree??plan.Target.Used+1)-1);
        if(generation>=2)Assert.Equal(plan.Plan.Item.DestinationValue,inserted.HeldItem);
        Assert.Equal(raw,library.Bank.Binaries[original.Sha256]);
        library.Open(library.PathName!,false);Assert.Equal(item,Assert.Single(CurrentItems(member)));
    }

    [Fact]
    public void UnifiedPlannerShowsKadabraMovesAndItemTogetherAndCollectsIndependentBlockers()
    {
        var source=Import(7,p=>{p.Species=64;p.CurrentLevel=40;p.HeldItem=234;p.Move1=(ushort)Move.Psyshock;p.Move2=(ushort)Move.DazzlingGleam;});
        var destination=Import(1);var member=Deposit(source);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.False(plan.Compatible);Assert.NotNull(plan.Plan);
        Assert.Contains(plan.Plan.Issues,i=>i.Key=="item" && i.After=="No held item");
        Assert.Contains(plan.Plan.Issues,i=>i.Title=="Psyshock");Assert.Contains(plan.Plan.Issues,i=>i.Title=="Dazzling Gleam");
        Assert.False(UniversalText.CanConfirm(plan,true));
        var choices=UniversalText.SuggestMoves(plan.Moves,new Dictionary<string,string>());
        var ready=library.PreviewTransfer(member,destination,1,universal:true,universalDecisions:choices);
        Assert.True(ready.Compatible,ready.Blocked);Assert.True(ready.Plan!.Ready);
        library.Transfer(ready,true);Assert.Equal("MetadataOnly",Assert.Single(CurrentItems(member)).State);

        // Eggs cannot be deposited from saves. Qualify their independent
        // blockers directly with an isolated, synthetic entity graph.
        var entity=new PK7{Species=650,IsEgg=true,HeldItem=234,Move1=(ushort)Move.Psyshock,CurrentLevel=5,Version=GameVersion.UM,Language=2,OriginalTrainerName="TEST",Nickname="TEST"};
        entity.RefreshChecksum();var bytes=new byte[232];entity.WriteDecryptedDataStored(bytes);
        var graph=new Collection(Guid.NewGuid(),[]).Data!;
        graph.Acquire(new("pk7",7,"Ultra Moon"),bytes,engine.InspectSeventh("pk7",bytes));
        var target=library.Current!.Saves.Single(s=>s.Info.Id==destination);
        var blocked=Assert.Throws<UniversalPlanRequired>(()=>engine.PrepareUniversal(graph,graph.Representations.Single().Id,target.Info,target.WorkingBytes??target.Bytes,false));
        Assert.Contains(blocked.Plan.Issues,i=>i.Key=="egg" && i.Kind==CompatibilityKind.Impossible);
        Assert.Contains(blocked.Plan.Issues,i=>i.Key=="species" && i.Kind==CompatibilityKind.Impossible);
        Assert.Contains(blocked.Plan.Issues,i=>i.Key.StartsWith("move.absent."));
        Assert.Contains(blocked.Plan.Issues,i=>i.Key=="item");
    }

    [Fact]
    public void MetadataItemReturnsOnceAcrossRepeatedTransfersAndRetry()
    {
        var source=Import(7,p=>p.HeldItem=234);var destination=Import(1);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        string? token=null;
        for(int turn=0;turn<4;turn++){
            bool returning=turn%2!=0;var save=returning?source:destination;
            var before=File.ReadAllBytes(library.PathName!);var baseline=library.Current;
            var plan=library.PreviewTransfer(member,save,1,returning: returning,universal:true);
            Assert.True(plan.Compatible,plan.Blocked);
            if(turn==0){
                store.Fail=true;Assert.Throws<IOException>(()=>library.Transfer(plan,true));
                Assert.Same(baseline,library.Current);Assert.Equal(before,File.ReadAllBytes(library.PathName!));
                Assert.DoesNotContain(library.Bank.Representations,UniversalPreservation.HasRecord);store.Fail=false;
            }
            library.Transfer(plan,true);
            Assert.Throws<InvalidOperationException>(()=>library.Transfer(plan,true));
            var item=Assert.Single(CurrentItems(member));token??=item.Token;Assert.Equal(token,item.Token);
            Assert.Equal(returning?"Attached":"MetadataOnly",item.State);
            Assert.Equal(returning?234:0,item.AttachedValue);
            Assert.All(library.Current!.AllSaves,s=>Assert.Equal(baseline!.AllSaves.Single(b=>b.Info.Id==s.Info.Id).Bytes,s.Bytes));
            if(returning){
                var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
                Assert.Equal(library.Bank.Binaries[original.Sha256],library.Bank.Binaries[rep.Sha256]);
            }
            library.MoveFromSave([member],box);
        }
    }

    [Fact]
    public void RemovedItemIsHistoricalEvidenceAndDoesNotRespawnOnReturn()
    {
        var source=Import(7,p=>p.HeldItem=234);var other=Import(6);var older=Import(1);var member=Deposit(source);
        var first=library.PreviewTransfer(member,other,1,universal:true);Assert.True(first.Compatible,first.Blocked);library.Transfer(first,true);
        library.MoveFromSave([member],box);
        library.AcceptEdit(library.PreviewEdit(library.EditBank(member),new Dictionary<string,string>{{"item","0"}}));
        var hop=library.PreviewTransfer(member,older,1,universal:true);Assert.True(hop.Compatible,hop.Blocked);library.Transfer(hop,true);
        Assert.Equal("Unknown",Assert.Single(CurrentItems(member)).State);
        library.MoveFromSave([member],box);
        var back=library.PreviewTransfer(member,source,1,returning:true,universal:true);
        Assert.True(back.Compatible,back.Blocked);Assert.Equal(0,back.Plan!.Item!.DestinationValue);library.Transfer(back,true);
        Assert.Equal("Unknown",Assert.Single(CurrentItems(member)).State);
    }

    [Fact]
    public void BagRequestIsDisabledAndMissingSourceStillAllowsMetadataPreservation()
    {
        var source=Import(7,p=>p.HeldItem=234);var destination=Import(1);var member=Deposit(source);
        var before=File.ReadAllBytes(library.PathName!);
        var disabled=library.PreviewTransfer(member,destination,1,universal:true,universalDecisions:new Dictionary<string,string>{{"item.action","bag"}});
        Assert.False(disabled.Compatible);Assert.Contains(disabled.Plan!.Issues,i=>i.Key=="item.action" && !i.Resolved);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var target=library.Current!.Saves.Single(s=>s.Info.Id==destination);
        var draft=engine.PrepareUniversal(library.Bank,rep.Id,target.Info,target.WorkingBytes??target.Bytes,false,saves:[]);
        Assert.False(draft.Plan!.Item!.Bag.Enabled);Assert.Contains("unavailable",draft.Plan.Item.Bag.Reason);
        Assert.Equal("MetadataOnly",Assert.Single(draft.Plan.Item.Custody).State);
    }

    [Fact]
    public void GenOneCatchRateNeverCreatesAHeldItem()
    {
        var source=Import(1,p=>((PK1)p).CatchRate=0x83);var destination=Import(2);var member=Deposit(source);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);Assert.Empty(plan.Plan!.Item!.Custody);Assert.Equal(0,plan.Plan.Item.DestinationValue);
        library.Transfer(plan,true);library.MoveFromSave([member],box);
        var back=library.PreviewTransfer(member,source,1,returning:true,universal:true);Assert.True(back.Compatible,back.Blocked);library.Transfer(back,true);
        var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        Assert.Equal(library.Bank.Binaries[original.Sha256],library.Bank.Binaries[rep.Sha256]);
    }

    [Fact]
    public void ExternalBagChangeInvalidatesAReviewedTransfer()
    {
        var source=Import(7,p=>p.HeldItem=234);var destination=Import(1);var member=Deposit(source);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);Assert.True(plan.Compatible,plan.Blocked);
        var before=File.ReadAllBytes(library.PathName!);var s=library.Current!.Saves.Single(s=>s.Info.Id==source);
        Assert.True(SaveUtil.TryGetSaveFile(s.WorkingBytes!,out var parsed));
        var bag=parsed.Inventory;var pouch=bag.Pouches.First(p=>p.CanContain(234));
        pouch.Items[0].Index=234;pouch.Items[0].Count=1;bag.CopyTo(parsed);parsed.Write().ToArray().CopyTo(s.WorkingBytes!,0);
        Assert.Throws<InvalidOperationException>(()=>library.Transfer(plan,true));Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        Assert.Equal("Bank",library.Bank.Current(member).Kind);
    }

    [Theory]
    [InlineData(3,false)] [InlineData(7,true)]
    public void LaterItemIsPreservedOrStoredWithoutRelaxingAuthenticTransfer(int generation,bool retained)
    {
        var source=Import(7,p=>p.HeldItem=776);var destination=Import(generation);var member=Deposit(source);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);Assert.Equal(retained?776:0,plan.Plan!.Item!.DestinationValue);
        if(generation==7)Assert.False(library.PreviewTransfer(member,destination,1).Compatible); // Authentic Z-Crystal gate stays strict.
        library.Transfer(plan,true);Assert.Equal(retained?"Attached":"MetadataOnly",Assert.Single(CurrentItems(member)).State);
    }

    [Fact]
    public void UnsupportedRememberedLearningEntryIsDisclosedAndRestoredWithoutEditingSource()
    {
        var source=Import(7,p=>p.RelearnMove1=(ushort)Move.PhotonGeyser);var destination=Import(6);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);Assert.Contains(plan.Plan!.Issues,i=>i.Key.StartsWith("relearn."));
        library.Transfer(plan,true);library.MoveFromSave([member],box);
        var back=library.PreviewTransfer(member,source,1,returning:true,universal:true);
        Assert.True(back.Compatible,back.Blocked);library.Transfer(back,true);
        var restored=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        Assert.Equal(library.Bank.Binaries[original.Sha256],library.Bank.Binaries[restored.Sha256]);
    }

    [Fact]
    public void PendingReturnShowsMoveConflictAlongsideRestorationChoices()
    {
        var source=Import(1);var destination=Import(7);var member=Deposit(source);
        var first=library.PreviewTransfer(member,destination,1,universal:true);Assert.True(first.Compatible,first.Blocked);library.Transfer(first,true);
        library.MoveFromSave([member],box);
        library.AcceptEdit(library.PreviewEdit(library.EditBank(member),new Dictionary<string,string>{{"move0",((ushort)Move.Psyshock).ToString()}}));
        var before=File.ReadAllBytes(library.PathName!);
        var pending=library.PreviewTransfer(member,source,1,returning:true,universal:true);
        Assert.False(pending.Compatible);
        Assert.Contains(pending.Decisions,q=>q.Key=="Move1");
        Assert.Contains(pending.Moves,m=>m.Name=="Psyshock" && !m.Resolved);
        Assert.Contains(pending.Plan!.Issues,i=>i.Key=="restore.Move1");
        Assert.Contains(pending.Plan.Issues,i=>i.Key=="move.1");
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        var choices=pending.Decisions.ToDictionary(q=>q.Key,_=>"earlier");
        var earlier=library.PreviewTransfer(member,source,1,returning:true,universal:true,universalDecisions:choices);
        Assert.True(earlier.Compatible,earlier.Blocked);Assert.DoesNotContain(earlier.Moves,m=>m.Name=="Psyshock");
    }
}

public class UniversalBagPolicyTests
{
    [Theory]
    [InlineData(-1,false)] [InlineData(0,true)] [InlineData(1,true)]
    public void CorrectPocketAndQuantityLimitsAreObservedWithoutAnyMutation(int excess,bool full)
    {
        var save=new SAV7USUM();var bag=save.Inventory;
        var proper=bag.Pouches.First(p=>p.CanContain(234));
        int limit=bag.GetMaxCount(proper.Type,234);
        for(int i=0;i<proper.Items.Length;i++){proper.Items[i].Index=234;proper.Items[i].Count=i==0?limit+excess:0;}
        // Available space in a different pocket must not count as capacity.
        var wrong=bag.Pouches.First(p=>!p.CanContain(234));wrong.Items[0].Index=234;wrong.Items[0].Count=1;
        bag.CopyTo(save);var before=save.Data.ToArray();
        var result=PkhexEngine.BagDepositOption(save,234,7);
        Assert.False(result.Enabled);Assert.Contains("disabled",result.Reason);
        Assert.Contains(full?"quantity/stack":"appears to have room",result.Reason);
        Assert.Equal(before,save.Data.ToArray());
    }

    [Fact]
    public void UnavailableUnwritableOrUnsupportedSourceNeverEnablesDeposit()
    {
        Assert.Contains("unavailable",PkhexEngine.BagDepositOption(null,234,7).Reason);
        Assert.Contains("not writable",PkhexEngine.BagDepositOption(new SAV7USUM(),234,7,false).Reason);
        Assert.Contains("catch-rate",PkhexEngine.BagDepositOption(new SAV1(),234,7).Reason);
        Assert.Contains("exact item",PkhexEngine.BagDepositOption(new SAV2(),700,7).Reason);
    }
}
