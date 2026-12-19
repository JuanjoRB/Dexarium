using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.SaveAdapters;
using Dexarium.Engine;
using PKHeX.Core;

public class TransferTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string file)=>Path.Combine(dir,file);
    readonly PkhexEngine engine=new();
    readonly GameBoy adapter;
    readonly Library lib;
    readonly Guid bank;
    public TransferTests()
    {
        adapter=new(engine,Registry.Default);
        lib=new(Fixture.Store,adapter,engine);
        lib.Open(PathOf("test.dexarium"),true);
        bank=lib.CreateBox("Transfers");
    }
    public void Dispose()=>Directory.Delete(dir,true);
    internal static byte[] Second(bool crystal=false,ushort species=25,ushort move=33,int item=0,int party=1,int pc=1,bool egg=false,string trainer="JO")
    {
        var save=new SAV2(LanguageID.English,crystal?GameVersion.C:GameVersion.GS){OT=trainer,TID16=321};
        PK2 Make(ushort id)=>new(){Species=id,Nickname="BUD",OriginalTrainerName="JO",TID16=321,
            CurrentLevel=10,Move1=move,HeldItem=item,IV_ATK=12,EV_DEF=49};
        for(int i=0;i<party;i++)save.SetPartySlotAtIndex(Make(1),i);
        for(int i=0;i<pc;i++)
        {
            var boxed=Make(species);
            boxed.IsEgg=egg;
            save.SetBoxSlotAtIndex(boxed,0,i);
        }
        return save.Write().Span[..32768].ToArray();
    }
    Guid Import(byte[] data,string title)
    {
        File.WriteAllBytes(PathOf(title+".sav"),data);
        lib.Import(PathOf(title+".sav"));
        var save=lib.Current!.Saves.Last();
        lib.Label(save,title);
        return save.Info.Id;
    }
    Original Save(Guid id)=>lib.Current!.Saves.Single(s=>s.Info.Id==id);
    Guid Deposit(Guid save)
    {
        var id=lib.WorkingSource(save).First(c=>c.Source!.Box>0).Capture!.Value;
        lib.MoveFromSave([id],bank);
        return id;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InspectorReadsPartyAndBoxTraining(bool crystal)
    {
        var report=engine.Analyze(Second(crystal));
        Assert.Equal(2,report.Pokemon.Length);
        Assert.All(report.Pokemon,m=>{
            Assert.Equal(12,m.Training.Single(s=>s.Stat=="Attack").DV);
            Assert.Equal(49,m.Training.Single(s=>s.Stat=="Defense").Experience);
        });
    }

    [Theory]
    [InlineData("Red")]
    [InlineData("Gold")]
    [InlineData("Crystal")]
    public void ScanTracksWorkingSlotsWithoutChangingTheArchive(string game)
    {
        var id=Import(game=="Red"?Fixture.Make():Second(game=="Crystal"),game);
        var save=lib.Current!.Saves.Single();
        var original=save.Bytes.ToArray();
        var archive=File.ReadAllBytes(lib.PathName!);
        var entries=lib.ScanLegality(save);
        Assert.Equal(new[]{new SourceSlot(id,0,1),new SourceSlot(id,1,1)},entries.Select(e=>e.Location));
        Assert.All(entries,e=>Assert.NotEqual(LegalityStatus.Unavailable,e.Result.Status));
        Assert.Equal(archive,File.ReadAllBytes(lib.PathName!));
        Assert.Equal(original,save.Bytes);
        lib.MoveFromSave([lib.WorkingSource(id).Last().Capture!.Value],bank);
        var updated=lib.Current!.Saves.Single();
        var working=updated.WorkingBytes!.ToArray();
        Assert.Equal(0,Assert.Single(lib.ScanLegality(updated)).Location.Box);
        Assert.Equal(working,updated.WorkingBytes);
    }

    [Fact]
    public void UnsupportedEggDoesNotPreventPartyAnalysis()
    {
        Import(Second(egg:true),"Gold");
        var report=lib.ScanLegality(lib.Current!.Saves.Single());
        Assert.NotEqual(LegalityStatus.Unavailable,report[0].Result.Status);
        Assert.Equal(LegalityStatus.Unavailable,report[1].Result.Status);
    }

    public static IEnumerable<object[]> Routes()
    {
        string[] games=["Red","Blue","Yellow","Gold","Silver","Crystal"];
        for(int i=0;i<games.Length;i++)
            for(int j=0;j<games.Length;j++)
                yield return [games[i],games[j],(i+j)%2];
    }

    [Theory]
    [MemberData(nameof(Routes))]
    public void RoundTrip(string from,string to,int box)
    {
        byte[] Data(string title,bool destination=false)
        {
            if(title is "Gold" or "Silver" or "Crystal")return Second(title=="Crystal",trainer:destination?"DEST":"JO");
            var raw=Fixture.Make(title=="Blue");
            if(title=="Yellow"){raw[0x29C3]=84;Fixture.Checksum(raw);}
            raw[0x30C0+22+8]=33;
            if(destination)raw[0x2606]++;
            Fixture.Checksum(raw);
            return raw;
        }
        var a=Data(from);
        var b=Data(to,true);
        var source=Import(a,from);
        var dest=Import(b,to);
        var member=Deposit(source);
        var rep=lib.Bank.Representations.Single(r=>r.PokemonId==member);
        var before=File.ReadAllBytes(PathOf("test.dexarium"));
        var plan=lib.PreviewTransfer(member,dest,box);
        Assert.True(plan.Compatible,plan.Blocked);
        Assert.Equal(before,File.ReadAllBytes(PathOf("test.dexarium")));
        lib.Transfer(plan);
        lib.Open(PathOf("test.dexarium"),false);
        Assert.Equal(dest,lib.Bank.Current(member).SaveId);
        Assert.Equal(b,Save(dest).Bytes);
        Assert.Equal(a,Save(source).Bytes);
        Assert.Equal(b,File.ReadAllBytes(PathOf(to+".sav")));
        var added=lib.Analyze(Save(dest)).Pokemon.Single(p=>p.Box==box && p.Slot==plan.Target.Used+1);
        Assert.Equal(rep.Attributes.Species,added.Species.ToString());
        Assert.Equal(rep.Attributes.Nickname,added.Nickname);
        Assert.Equal(rep.Attributes.Moves,added.Observations!.Moves);
        var transferred=lib.Bank.Representations.Single(r=>r.ParentId==rep.Id);
        Assert.Equal(Digest.Hash(lib.Bank.Binaries[transferred.Sha256]),transferred.Sha256);
        lib.ExportWorking(dest,PathOf("out.sav"));
        Assert.Equal(Save(dest).WorkingBytes,File.ReadAllBytes(PathOf("out.sav")));
        Assert.Equal(rep.Sha256,Digest.Hash(lib.Bank.Binaries[rep.Sha256]));
        Assert.Contains(lib.Bank.History,h=>h.PokemonId==member && h.Destination?.SaveId==dest);
        Assert.Throws<InvalidOperationException>(()=>lib.Transfer(plan));
        lib.MoveFromSave([member],bank);
        Assert.Equal("Bank",lib.Bank.Current(member).Kind);
        Assert.Equal(b,Save(dest).WorkingBytes??Save(dest).Bytes);
        var back=lib.PreviewTransfer(member,source,1,true);
        Assert.True(back.Compatible,back.Blocked);
        lib.Transfer(back);
        Assert.Equal(source,lib.Bank.Current(member).SaveId);
    }

    [Theory]
    [InlineData(152,33,0,false,"151")]
    [InlineData(25,166,0,false,"move")]
    [InlineData(25,33,158,false,"Mail")]
    [InlineData(25,33,6,false,"item")]
    [InlineData(25,33,0,true,"Egg")]
    public void Restricted(int species,int move,int item,bool egg,string why)
    {
        var source=Import(Second(false,(ushort)species,(ushort)move,item,egg:egg),"Gold");
        var dest=Import(Fixture.Make(),"Red");
        var id=Deposit(source);
        var plan=lib.PreviewTransfer(id,dest,1);
        Assert.Contains(why,plan.Blocked);
        Assert.Throws<InvalidOperationException>(()=>lib.Transfer(plan));
        Assert.Null(Save(dest).WorkingBytes);
        Assert.Equal("Bank",lib.Bank.Current(id).Kind);
    }

    [Fact]
    public void FullSlotsLastPartyAndInactiveBox()
    {
        var source=Import(Fixture.Make(),"Red");
        var dest=Import(Second(party:6,pc:20),"Silver");
        var id=Deposit(source);
        Assert.Throws<InvalidOperationException>(()=>lib.MoveFromSave([lib.WorkingSource(source).Single().Capture!.Value],bank));
        Assert.Contains("full",lib.PreviewTransfer(id,dest,0).Blocked);
        Assert.Contains("full",lib.PreviewTransfer(id,dest,1).Blocked);
        Assert.False(lib.PreviewTransfer(id,dest,15).Compatible);
        lib.Transfer(lib.PreviewTransfer(id,dest,14));
        Assert.Equal(27,lib.Analyze(Save(dest)).Pokemon.Length);
        Assert.Equal(19,lib.Targets(dest).Single(t=>t.Box==14).Free);
    }

    [Fact]
    public void RejectUnsupportedRouteAndDamagedSource()
    {
        var source=Import(Fixture.Make(),"Red");
        var id=Deposit(source);
        var rep=lib.Bank.Representations.Single(r=>r.PokemonId==id);
        var bytes=lib.Bank.Binaries[rep.Sha256];
        var rules=new TransferCompatibility(engine,Registry.Default);
        Assert.Throws<InvalidDataException>(()=>rules.Prepare(rep,bytes,Save(source).Info with {Format="gen3"},false));
        Assert.Throws<InvalidDataException>(()=>rules.Prepare(rep,[0],Save(source).Info,false));
        Assert.Contains("Return",lib.PreviewTransfer(id,source,1).Blocked);
    }

    [Fact]
    public void FailedCommitKeepsBankAndBothRevisions()
    {
        var source=Import(Fixture.Make(),"Red");
        var dest=Import(Second(true),"Crystal");
        var id=Deposit(source);
        var archive=PathOf("test.dexarium");
        var interrupted=new Library(new Interrupted(),adapter,engine);
        interrupted.Open(archive,false);
        var before=File.ReadAllBytes(archive);
        var preview=interrupted.PreviewTransfer(id,dest,0);
        Assert.True(preview.Compatible,preview.Blocked);
        Assert.Throws<IOException>(()=>interrupted.Transfer(preview));
        Assert.Equal(before,File.ReadAllBytes(archive));
        Assert.Equal("Bank",interrupted.Bank.Current(id).Kind);
        Assert.Null(interrupted.Current!.Saves.Last().WorkingBytes);
        Assert.DoesNotContain(interrupted.Bank.History,h=>h.Action=="TransferToSave");
    }
    sealed class Interrupted:IArchive
    {
        public Collection Open(string path)=>Fixture.Store.Open(path);
        public void Publish(string path,Collection value,string? hash)
        {
            Assert.NotNull(value.Saves.Last().WorkingBytes);
            throw new IOException("Interrupted");
        }
    }

    [Fact]
    public void ChecksumAndMirrorGuards()
    {
        var bytes=Second();
        bytes[0x2D69]++;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(bytes));
        var source=Import(Fixture.Make(),"Red");
        var id=Deposit(source);
        var conflict=Second(true);
        conflict[0x2D10+22+8]++;
        var dest=Import(conflict,"Crystal");
        Assert.Contains("disagree",lib.PreviewTransfer(id,dest,1).Blocked);
        Assert.Null(Save(dest).WorkingBytes);
    }

    [Fact]
    public void IncomingPartyCannotBeWithdrawnAsLastMember()
    {
        var source=Import(Second(item:3),"Gold");
        var dest=Import(Fixture.Make(),"Red");
        var incoming=Deposit(source);
        lib.Transfer(lib.PreviewTransfer(incoming,dest,0));
        var old=lib.WorkingSource(dest).First(c=>c.Source!.Box==0).Capture!.Value;
        lib.MoveFromSave([old],bank);
        Assert.Throws<InvalidOperationException>(()=>lib.MoveFromSave([incoming],bank));
        Assert.Equal(dest,lib.Bank.Current(incoming).SaveId);
        Assert.Single(lib.Analyze(Save(dest)).Pokemon,p=>p.Box==0);
    }
}
