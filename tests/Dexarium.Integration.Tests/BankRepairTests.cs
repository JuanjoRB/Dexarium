using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using PKHeX.Core;

public class BankRepairTests:IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string Archive=>Path.Combine(dir,"fix.dexarium");
    readonly Library lib=new(Fixture.Store,Fixture.Adapter,new PkhexEngine());
    public void Dispose()=>Directory.Delete(dir,true);

    Guid Deposit(byte level)
    {
        lib.Open(Archive,true);
        var box=lib.CreateBox("Test");
        var p=new PK1(false){Species=1,Nickname="BULBASAUR",OriginalTrainerName="RED",TID16=12345,
            CurrentLevel=level,Move1=165,Move2=45,DV16=0xAB98};
        p.ResetPartyStats();
        return lib.DepositBatch([new(new("test.pk1",new("pk1-int",1),new(),PokeList1.WrapSingle(p)))],box).Single();
    }

    [Fact]
    public void DiscardAndAcceptanceAreIsolated()
    {
        var id=Deposit(5);
        var original=lib.Bank.Representations.Single();
        var before=File.ReadAllBytes(Archive);
        var proposal=lib.PreviewFix(id,Repair.Moves);
        Assert.Equal(before,File.ReadAllBytes(Archive));
        Assert.Single(lib.Bank.Representations);
        Assert.Throws<InvalidOperationException>(()=>lib.PreviewRebuild(proposal,true));
        Assert.Equal(LegalityStatus.Legal,lib.AcceptFix(proposal).Status);
        Assert.Throws<InvalidOperationException>(()=>lib.AcceptFix(proposal));
        lib.Open(Archive,false);
        var edited=lib.Bank.Representations.Single(r=>r.Kind=="Edited");
        Assert.Equal(original.Id,edited.ParentId);
        Assert.Equal(edited.Id,lib.Bank.Pokemon.Single().Preferred);
        Assert.Equal(original.Sha256,Digest.Hash(lib.Bank.Binaries[original.Sha256]));
        Assert.Equal("Suggested moves",lib.Bank.History.Last().Action);
    }

    [Fact]
    public void RebuildRequiresSeparateConfirmationAndAcceptance()
    {
        var id=Deposit(1);
        var before=File.ReadAllBytes(Archive);
        Assert.Throws<InvalidOperationException>(()=>lib.PreviewFix(id,Repair.Rebuild));
        var prior=lib.PreviewFix(id,Repair.Preserve);
        Assert.True(prior.CanRebuild,prior.Message);
        Assert.Throws<InvalidOperationException>(()=>lib.PreviewRebuild(prior,false));
        var preview=lib.PreviewRebuild(prior,true);
        Assert.Equal(before,File.ReadAllBytes(Archive));
        Assert.True(preview.CanAccept,preview.Message);
        Assert.Contains(preview.Changes,c=>c.Field=="Level");
        Assert.Equal(LegalityStatus.Legal,lib.AcceptFix(preview).Status);
        Assert.Equal("Encounter rebuild",lib.Bank.History.Last().Action);
    }

    [Fact]
    public void FixingACopiedPokemonLeavesTheSaveAndOriginalSlotIntact()
    {
        lib.Open(Archive,true);
        var box=lib.CreateBox("Copies");
        var data=Fixture.Make();
        data[0x30C0+22+8]=165;
        Fixture.Checksum(data);
        var path=Path.Combine(dir,"test.sav");
        File.WriteAllBytes(path,data);
        lib.Import(path);
        var save=lib.Current!.Saves.Single();
        var slot=lib.WorkingSource(save.Info.Id).Last();
        var id=lib.DepositBatch([new(slot)],box).Single();
        var preview=lib.PreviewFix(id,Repair.Moves);
        Assert.True(preview.CanAccept,preview.Message);
        lib.AcceptFix(preview);
        lib.Open(Archive,false);
        Assert.Equal(data,lib.Current!.Saves.Single().Bytes);
        Assert.Null(lib.Current.Saves.Single().WorkingBytes);
        Assert.Equal(slot.Bytes,lib.WorkingSource(save.Info.Id).Last().Bytes);
        Assert.Equal(data,File.ReadAllBytes(path));
    }

    sealed class Interrupted:IArchive
    {
        public Collection Open(string path)=>Fixture.Store.Open(path);
        public void Publish(string path,Collection value,string? hash)=>throw new IOException("Interrupted");
    }

    [Fact]
    public void InterruptedAcceptanceRollsBack()
    {
        var id=Deposit(5);
        var before=File.ReadAllBytes(Archive);
        var interrupted=new Library(new Interrupted(),Fixture.Adapter,new PkhexEngine());
        interrupted.Open(Archive,false);
        var preview=interrupted.PreviewFix(id,Repair.Moves);
        Assert.Throws<IOException>(()=>interrupted.AcceptFix(preview));
        Assert.Single(interrupted.Bank.Representations);
        Assert.Equal(before,File.ReadAllBytes(Archive));
    }

    [Fact]
    public void ChangedArchiveRejectsPendingFix()
    {
        var id=Deposit(5);
        var preview=lib.PreviewFix(id,Repair.Moves);
        lib.CreateBox("Other");
        Assert.Throws<InvalidOperationException>(()=>lib.AcceptFix(preview));
        Assert.Single(lib.Bank.Representations);
    }
}
