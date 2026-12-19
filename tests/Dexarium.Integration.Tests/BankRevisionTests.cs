using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Presentation;

public class BankRevisionTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    readonly Library lib=new(Fixture.Store,Fixture.Adapter,new PkhexEngine());
    readonly BankModel bank;
    string PathOf(string name)=>Path.Combine(dir,name);
    string Archive=>PathOf("team.dexarium");
    string Backup=>PathOf("team.previous.dexarium");
    Original Save=>lib.Current!.Saves.Single();
    Guid[] Members=>bank.WorkingSource(Save.Info.Id).Select(c=>c.Capture!.Value).ToArray();
    public BankRevisionTests()
    {
        File.WriteAllBytes(PathOf("blue.sav"),Fixture.Make(true));
        lib.Open(Archive,true);
        lib.Import(PathOf("blue.sav"));
        bank=new(lib);
        bank.Create("Team",3);
    }
    public void Dispose()=>Directory.Delete(dir,true);

    [Fact]
    public void InspectorMovesOnlyTheVerifiedSlotToTheChosenBox()
    {
        var target=bank.Box!.Id;
        bank.Create("Other");
        var save=Save.Info.Id;
        var slot=lib.Analyze(Save).Pokemon.Single(m=>m.Box==7);
        Assert.Throws<InvalidOperationException>(()=>bank.WorkingMember(save,slot with {Box=1}));
        var id=bank.WorkingMember(save,slot);
        bank.MoveFromSave([id],target);
        var stored=Assert.Single(bank.Entries());
        Assert.Equal(target,stored.Box.Id);
        Assert.Equal(id,stored.Id);
        Assert.Equal(new[]{0,1},lib.Analyze(Save).Pokemon.Select(m=>m.Box));
        Assert.Equal(Fixture.Make(true),Save.Bytes);
    }

    [Fact]
    public void LastPartyAndFailedPublicationLeaveBothSidesUntouched()
    {
        var before=File.ReadAllBytes(Archive);
        Assert.Throws<InvalidOperationException>(()=>bank.MoveFromSave([Members[0]]));
        Assert.Throws<InvalidOperationException>(()=>bank.MoveFromSave(Members));
        var interrupted=new Library(new Interrupted(),Fixture.Adapter);
        interrupted.Open(Archive,false);
        Assert.Throws<IOException>(()=>interrupted.MoveFromSave([Members[1]],bank.Box!.Id));
        Assert.Null(interrupted.Current!.Saves.Single().WorkingBytes);
        Assert.Empty(new BankModel(interrupted).Entries());
        Assert.Equal(before,File.ReadAllBytes(Archive));
    }
    sealed class Interrupted:IArchive
    {
        public Collection Open(string path)=>Fixture.Store.Open(path);
        public void Publish(string path,Collection value,string? hash)
        {
            Assert.NotNull(value.Saves.Single().WorkingBytes);
            Assert.Contains(value.Data!.Pokemon,p=>p.Status=="Stored");
            throw new IOException();
        }
    }

    [Fact]
    public void MoveBoxesRestartAndExport()
    {
        bank.MoveFromSave([Members[1]]);
        lib.Open(Archive,false);
        bank.MoveFromSave([Members[1]]);
        Assert.Single(Members);
        Assert.Equal(2,bank.Entries().Length);
        var working=Save.WorkingBytes!;
        Assert.Single(Fixture.Adapter.Read(working).Pokemon);
        Assert.Equal(0,working[0x6000]);
        Assert.Equal(0,working[0x30C0]);
        Assert.Equal(unchecked((byte)~working[0x6000..0x7A4C].Sum(x=>(int)x)),working[0x7A4C]);
        Assert.Equal(Fixture.Make(true),Save.Bytes);
        Assert.Throws<IOException>(()=>lib.ExportWorking(Save.Info.Id,PathOf("blue.sav")));
        Assert.Equal(Save.Bytes,File.ReadAllBytes(PathOf("blue.sav")));
        lib.ExportWorking(Save.Info.Id,PathOf("working.sav"));
        Assert.Equal(working,File.ReadAllBytes(PathOf("working.sav")));
    }

    [Fact]
    public void StableCoordinatesAfterPartyCompaction()
    {
        var data=Fixture.Make();
        const int party=0x2F2C,body=party+8,names=body+264;
        data[party]=3;
        data[party+4]=255;
        for(int i=1;i<3;i++)
        {
            data[party+1+i]=data[party+1];
            Array.Copy(data,body,data,body+i*44,44);
            foreach(var n in new[]{names,names+66})Array.Copy(data,n,data,n+i*11,11);
            data[names+66+i*11]+=(byte)i;
        }
        Fixture.Checksum(data);
        File.WriteAllBytes(PathOf("red.sav"),data);
        lib.Import(PathOf("red.sav"));
        var id=lib.Current!.Saves.Last().Info.Id;
        var ids=bank.WorkingSource(id).Select(x=>x.Capture!.Value).ToArray();
        bank.MoveFromSave([ids[0]]);
        bank.MoveFromSave([ids[2]]);
        var remaining=lib.Analyze(lib.Current!.Saves.Last()).Pokemon.Single(x=>x.Box==0);
        Assert.Equal("CUD",remaining.Nickname);
        Assert.Equal(1,remaining.Slot);
    }

    [Fact]
    public void PreviewSwapRemovalRestoreAndRelocation()
    {
        bank.MoveFromSave(Members[1..]);
        var box=bank.Box!.Id;
        var first=bank.Preview(box,1)!;
        Assert.Contains("TAIL",first.Heading);
        Assert.Contains("Gen 1",first.Origin);
        Assert.DoesNotContain("Unknown",first.Origin+first.Summary);
        Assert.Empty(first.Moves);
        Assert.Equal(5,bank.Training(first).Length);
        Assert.Null(bank.Preview(box,3));
        bank.Clear();
        bank.Selected.Add(first.Id);
        bank.Swap(bank.Preview(box,2)!);
        Assert.Equal(first.Id,bank.Preview(box,2)!.Id);
        bank.Remove();
        Assert.Null(bank.Preview(box,2));
        Assert.Equal(first.Rep.Sha256,Assert.Single(bank.Removed()).Sha256);
        bank.Restore(first.Id);
        bank.Create("Other",2);
        var target=bank.Box!.Id;
        bank.Switch(box);
        bank.RelocateAndDelete(target);
        lib.Open(Archive,false);
        Assert.Equal(target,Assert.Single(bank.Boxes).Id);
        Assert.Equal(2,bank.Entries().Length);
        Assert.Contains(bank.Graph.History,h=>h.Action=="Removal");
    }

    [Fact]
    public void RotateOnlyOnMutationsAndCleanVerifiedAncestors()
    {
        var old=File.ReadAllBytes(Backup);
        bank.Rename("Team");
        Assert.Equal(old,File.ReadAllBytes(Backup));
        var legacy=PathOf($"{lib.Current!.Id}.{Digest.Hash(old)}.previous.dexarium");
        File.WriteAllBytes(legacy,old);
        var before=File.ReadAllBytes(Archive);
        bank.MoveFromSave([Members[1]]);
        Assert.Equal(before,File.ReadAllBytes(Backup));
        bank.Export([bank.Entries().Single().Rep.Id],false,dir);
        Assert.Equal(before,File.ReadAllBytes(Backup));
        Assert.Equal(1,lib.Cleanup());
        Assert.False(File.Exists(legacy));
        Assert.Single(Directory.GetFiles(dir,"*.previous.dexarium"));
        Assert.Equal(lib.Current.Id,Fixture.Store.Open(Backup).Id);
    }

    [Fact]
    public void InterruptedUpdatePreservesPreviousAndCurrent()
    {
        var previous=File.ReadAllBytes(Backup);
        var current=File.ReadAllBytes(Archive);
        var broken=new Library(new Dexarium.Archive.ZipStore(new BrokenCatalog()),Fixture.Adapter);
        broken.Open(Archive,false);
        Assert.Throws<IOException>(()=>broken.MoveFromSave([Members[1]],bank.Box!.Id));
        Assert.Equal(previous,File.ReadAllBytes(Backup));
        Assert.Equal(current,File.ReadAllBytes(Archive));
        Assert.Null(Fixture.Store.Open(Archive).Saves.Single().WorkingBytes);
        Assert.Empty(Directory.GetFiles(dir,"*.tmp"));
    }
    sealed class BrokenCatalog:ICatalog
    {
        public byte[] Build(Collection archive)=>throw new IOException("Interrupted while staging");
    }

    [Fact]
    public void DamagedBackupBlocksRotationAndCleanup()
    {
        var before=File.ReadAllBytes(Archive);
        File.WriteAllBytes(Backup,[1,2,3]);
        Assert.Throws<InvalidDataException>(()=>bank.Rename("Unsafe"));
        Assert.Throws<InvalidDataException>(()=>lib.Cleanup());
        Assert.Equal(before,File.ReadAllBytes(Archive));
        Assert.Equal(new byte[]{1,2,3},File.ReadAllBytes(Backup));
    }
}
