using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.SaveAdapters;

public sealed class SaveManagementTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string FileAt(string name)=>Path.Combine(dir,name);
    string Archive=>FileAt("test.dexarium");
    readonly Library lib=new(Fixture.Store,new GameBoy(new PkhexEngine(),Registry.Default),new PkhexEngine());
    public SaveManagementTests()=>lib.Open(Archive,true);
    public void Dispose()=>Directory.Delete(dir,true);
    string Input(string name,Action<byte[]>? change=null)
    {
        var data=Fixture.Make();
        change?.Invoke(data);
        Fixture.Checksum(data);
        File.WriteAllBytes(FileAt(name),data);
        return FileAt(name);
    }

    [Fact]
    public void GenerationNameAndIdMustAllMatch()
    {
        lib.Import(Input("one.sav"));
        Assert.Null(lib.Import(Input("name.sav",b=>b[0x2598]++)));
        Assert.Null(lib.Import(Input("id.sav",b=>b[0x2606]++)));
        var save=new PKHeX.Core.SAV2(PKHeX.Core.LanguageID.English,PKHeX.Core.GameVersion.C){OT="RED",TID16=258};
        var mon=new PKHeX.Core.PK2 {Species=1,Nickname="BUD",OriginalTrainerName="RED",CurrentLevel=5};
        save.SetPartySlotAtIndex(mon,0);
        save.SetBoxSlotAtIndex(mon,0,0);
        File.WriteAllBytes(FileAt("crystal.sav"),save.Write().Span[..32768].ToArray());
        Assert.Null(lib.Import(FileAt("crystal.sav")));
        Assert.Equal(4,lib.Current!.Saves.Length);
        var before=File.ReadAllBytes(Archive);
        Assert.NotNull(lib.Import(Input("yellow.sav",b=>b[0x29C3]=84)));
        Assert.Equal("one.sav",Assert.Single(lib.Conflict!.Matches).Info.Filename);
        lib.CancelImport();
        Assert.Throws<InvalidOperationException>(lib.KeepBoth);
        Assert.Equal(before,File.ReadAllBytes(Archive));
    }

    [Fact]
    public void ByteIdenticalProfilesRequireAnExplicitChoice()
    {
        lib.Import(Input("game.sav"));
        lib.Import(Input("game.srm"));
        Assert.Single(lib.Current!.Saves);
        lib.KeepBoth();
        lib.Open(Archive,false);
        Assert.Equal(2,lib.Current.Saves.Select(s=>s.Info.Id).Distinct().Count());
        Assert.Single(lib.Current.Saves.Select(s=>s.Info.Hash).Distinct());
        Assert.Equal(4,lib.Bank.Pokemon.Count);
        lib.Import(Input("next.sav",b=>b[0x2CED]++));
        var matches=lib.Conflict!.Matches;
        Assert.Equal(2,matches.Length);
        lib.Overwrite(matches[1].Info.Id);
        Assert.Equal(matches[0].Info.Id,lib.Current.Saves[0].Info.Id);
        Assert.Equal(matches[1].Info.Id,Assert.Single(lib.Current.Retained).Info.Id);
    }

    [Fact]
    public void OverwritePreservesWorkingAndOriginalAcrossBackupRotation()
    {
        lib.Import(Input("game.sav"));
        var id=lib.Current!.Saves.Single().Info.Id;
        var member=lib.WorkingSource(id).Last().Capture!.Value;
        lib.MoveFromSave([member],lib.CreateBox("Box"));
        var working=lib.Current.Saves.Single().WorkingBytes!;
        var before=File.ReadAllBytes(Archive);
        var path=Input("updated.sav",b=>b[0x2CED]++);
        lib.Import(path);
        lib.Overwrite(id);
        Assert.Equal(before,File.ReadAllBytes(FileAt("test.previous.dexarium")));
        Assert.Equal(File.ReadAllBytes(path),lib.Current.Saves.Single().Bytes);
        lib.CreateBox("Rotate");
        lib.Open(Archive,false);
        var previous=Assert.Single(lib.Current.Retained);
        Assert.Equal(Fixture.Make(),previous.Bytes);
        Assert.Equal(working,previous.WorkingBytes);
        Assert.Equal("Bank",lib.Bank.Current(member).Kind);
        lib.RestoreSave(id);
        lib.ExportWorking(id,FileAt("out.sav"));
        Assert.Equal(working,File.ReadAllBytes(FileAt("out.sav")));
        Assert.Equal(2,lib.Current.Saves.Length);
    }

    [Fact]
    public void RemovingSourceAndDestinationPreservesTransfers()
    {
        lib.Import(Input("first.sav"));
        lib.Import(Input("second.sav",b=>b[0x2606]++));
        var ids=lib.Current!.Saves.Select(s=>s.Info.Id).ToArray();
        var member=lib.WorkingSource(ids[0]).Last().Capture!.Value;
        lib.MoveFromSave([member],lib.CreateBox("Travel"));
        lib.Transfer(lib.PreviewTransfer(member,ids[1],1));
        foreach(var id in ids)lib.RemoveSave(id);
        lib.Open(Archive,false);
        Assert.Empty(lib.Current.Saves);
        Assert.Equal(2,lib.Current.Retained.Length);
        lib.Bank.Validate(lib.Current.AllSaves);
        Assert.Equal(ids[1],lib.Bank.Current(member).SaveId);
        lib.RestoreSave(ids[1]);
        Assert.Contains(lib.WorkingSource(ids[1]),p=>p.Capture==member);
    }

    [Fact]
    public void UnreferencedDeletionRequiresConfirmation()
    {
        var path=Input("original.sav",b=>{
            foreach(int offset in new[]{0x2F2C,0x30C0}){b[offset]=0;b[offset+1]=255;}
        });
        lib.Import(path);
        var id=lib.Current!.Saves.Single().Info.Id;
        Assert.Throws<InvalidOperationException>(()=>lib.RemoveSave(id));
        lib.RemoveSave(id,true);
        lib.Open(Archive,false);
        Assert.Empty(lib.Current.AllSaves);
        Assert.True(File.Exists(path));
        Assert.Single(Fixture.Store.Open(FileAt("test.previous.dexarium")).Saves);
    }

    [Fact]
    public void PublicationFailureLeavesProfilesAlone()
    {
        lib.Import(Input("first.sav"));
        var id=lib.Current!.Saves.Single().Info.Id;
        var before=File.ReadAllBytes(Archive);
        var interrupted=new Library(new Interrupted(),Fixture.Adapter);
        interrupted.Open(Archive,false);
        interrupted.Import(Input("second.sav",b=>b[0x2CED]++));
        Assert.Throws<IOException>(()=>interrupted.Overwrite(id));
        Assert.Throws<IOException>(()=>interrupted.RemoveSave(id));
        Assert.Empty(interrupted.Current!.Retained);
        Assert.Equal(id,Assert.Single(interrupted.Current.Saves).Info.Id);
        Assert.Equal(before,File.ReadAllBytes(Archive));
    }

    [Fact]
    public void LegacyOverwriteMigratesWithItsRecoveryCopy()
    {
        var legacy=FileAt("legacy.dexarium");
        Fixture.Store.Publish(legacy,new Collection(Guid.NewGuid(),[],1),null);
        lib.Open(legacy,false);
        lib.Import(Input("old.sav"));
        var id=lib.Current!.Saves.Single().Info.Id;
        lib.Import(Input("new.sav",b=>b[0x2CED]++));
        lib.Overwrite(id);
        lib.Migrate(legacy,FileAt("new.dexarium"));
        lib.Open(FileAt("new.dexarium"),false);
        Assert.Equal(id,Assert.Single(lib.Current.Retained).Info.Id);
        Assert.Equal("new.sav",Assert.Single(lib.Current.Saves).Info.Filename);
        Assert.True(lib.Current.References(id));
        lib.RestoreSave(id);
        Assert.Equal(Fixture.Make(),lib.Current.Saves.Last().Bytes);
    }

    [Fact]
    public void StaleOverwriteCannotReplaceANewerRevision()
    {
        lib.Import(Input("first.sav"));
        var id=lib.Current!.Saves.Single().Info.Id;
        lib.Import(Input("second.sav",b=>b[0x2CED]++));
        var other=new Library(Fixture.Store,Fixture.Adapter);
        other.Open(Archive,false);
        other.CreateBox("Newer");
        var before=File.ReadAllBytes(Archive);
        Assert.Throws<IOException>(()=>lib.Overwrite(id));
        Assert.Equal(before,File.ReadAllBytes(Archive));
        Assert.Empty(lib.Current.Retained);
    }

    sealed class Interrupted:IArchive
    {
        public Collection Open(string path)=>Fixture.Store.Open(path);
        public void Publish(string path,Collection value,string? hash)=>throw new IOException("Interrupted");
    }
}
