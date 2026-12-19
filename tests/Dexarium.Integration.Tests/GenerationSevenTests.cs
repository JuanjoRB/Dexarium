using Dexarium.Application;
using Dexarium.Presentation;
using Dexarium.Completion;
using Dexarium.SpriteCatalog;
using Dexarium.Domain;
using Dexarium.SaveAdapters;
using Dexarium.Engine;
using PKHeX.Core;

public class GenerationSevenTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string file)=>Path.Combine(dir,file);
    readonly PkhexEngine engine=new();
    readonly GameBoy adapter;
    readonly Library lib;
    readonly Guid bank;
    public GenerationSevenTests()
    {
        adapter=new(engine,Registry.Default);
        lib=new(Fixture.Store,adapter,engine);
        lib.Open(PathOf("test.dexarium"),true);
        bank=lib.CreateBox("Transfers");
    }
    public void Dispose()=>Directory.Delete(dir,true);

    Guid Import(byte[] data)
    {
        File.WriteAllBytes(PathOf("main"),data);
        lib.Import(PathOf("main"));
        return lib.Current!.Saves.Last().Info.Id;
    }
    Original Save(Guid id)=>lib.Current!.Saves.Single(s=>s.Info.Id==id);
    Guid Deposit(Guid save)
    {
        var id=lib.WorkingSource(save).First(c=>c.Source!.Box>0).Capture!.Value;
        lib.MoveFromSave([id],bank);
        return id;
    }

    [Theory]
    [InlineData(0,"pk7")]
    [InlineData(0,"ek7")]
    [InlineData(3,"pk7")]
    [InlineData(3,"ek7")]
    public void Standalone(int box,string ext)
    {
        var bytes=Make(GameVersion.SN);
        var report=adapter.Read(bytes);
        var slot=adapter.ReadSlot(bytes,report,report.Pokemon.First(m=>m.Box==box));
        var clear=engine.ExportSeventh(slot.Format,slot.Bytes,false);
        var path=PathOf("test."+ext);
        File.WriteAllBytes(path,ext=="pk7"?clear:slot.Bytes);
        lib.DepositBatch([new(lib.Standalone(path))],bank);
        var r=Assert.Single(lib.Bank.Representations);
        var encrypted=lib.ExportBatch([r.Id],false,dir,true);
        Assert.Equal(slot.Bytes,File.ReadAllBytes(Directory.GetFiles(encrypted,"*.ek7").Single()));
        var folder=lib.ExportBatch([r.Id],true,dir);
        Assert.Equal(clear,File.ReadAllBytes(Directory.GetFiles(folder,"*.pk7").Single()));
        var edit=lib.EditBank(r.PokemonId);
        lib.AcceptEdit(lib.PreviewEdit(edit,new Dictionary<string,string>{{"level","35"}}));
        Assert.Equal(35,lib.Bank.Representations.Last().Attributes.Level);
        var corrupt=clear.ToArray();
        corrupt[42]^=1;
        Assert.Throws<InvalidDataException>(()=>engine.InspectSeventh("pk7",corrupt));
        Assert.Throws<InvalidDataException>(()=>engine.InspectSeventh("ek7",clear));
    }

    internal static byte[] Make(GameVersion game,ushort id=111,ushort species=722,int item=0,bool team=false)
    {
        SAV7 s=game is GameVersion.SN or GameVersion.MN?new SAV7SM():new SAV7USUM();
        s.Version=game;
        s.Language=2;
        s.OT="ALOLA";
        s.TID16=id;
        s.BoxesUnlocked=30;

        var p=new PK7{Species=species,EncryptionConstant=1234567,PID=45678,Language=2,
            OriginalTrainerName="RED",Nickname="BUD",IsNicknamed=true,Move1=33,CurrentLevel=25,
            HeldItem=item,Version=game,TID16=123};
        p.RefreshAbility(0);
        p.ResetPartyStats();
        s.SetPartySlotAtIndex(p,0);
        s.SetPartySlotAtIndex(p,1);
        s.SetBoxSlotAtIndex(p,2,4);
        s.SetBoxName(0,"Alola");
        if(team)s.BoxLayout.TeamSlots[0]=64;
        BitConverter.GetBytes(0x42454546).CopyTo(s.Data[^0x1F0..]);
        var bytes=s.Write().ToArray();
        return bytes;
    }

    [Theory]
    [InlineData(GameVersion.SN)]
    [InlineData(GameVersion.MN)]
    [InlineData(GameVersion.US)]
    [InlineData(GameVersion.UM)]
    public void EmptySlotsWithMetadataSurviveWorkingSaveAndAcceptArrivals(GameVersion game)
    {
        SAV7 save=game is GameVersion.SN or GameVersion.MN?new SAV7SM(Make(game)):new SAV7USUM(Make(game));
        var empty=new PK7{EncryptionConstant=1234567,PID=4321};
        empty.RefreshChecksum();
        var bytes=new byte[232];
        empty.WriteDecryptedDataStored(bytes);
        PokeCrypto.Encrypt67(bytes);
        int offset=save.GetBoxSlotOffset(2,22);
        bytes.CopyTo(save.Data.Slice(offset,232));
        var original=save.Write().ToArray();
        var snapshot=original.ToArray();
        var parsed=new AlolaSave(original);
        Assert.Equal(3,parsed.Report.Pokemon.Length);
        var output=parsed.Compose(Guid.NewGuid(),new Dictionary<SourceSlot,string>(),[],new Dictionary<SourceSlot,byte[]>());
        Assert.Equal(bytes,output.AsSpan(offset,232).ToArray());
        Assert.Equal(snapshot,original);
        parsed=new AlolaSave(original);
        var member=parsed.Report.Pokemon.First(p=>p.Box>0);
        var incoming=parsed.Slot(member).Bytes;
        output=parsed.Compose(Guid.NewGuid(),new Dictionary<SourceSlot,string>(),[new Arrival(3,incoming,23)],new Dictionary<SourceSlot,byte[]>());
        Assert.Equal(4,new AlolaSave(output).Report.Pokemon.Length);
        Assert.Equal(incoming,output.AsSpan(offset,232).ToArray());
        Assert.Equal(snapshot,original);
    }

    [Fact]
    public void UltraMoonPartyWithStringPaddingPreservesEncryptedRecord()
    {
        var save=new SAV7USUM(Make(GameVersion.UM));
        var record=save.Data.Slice(save.GetPartyOffset(0),260);
        var clear=record.ToArray();
        PokeCrypto.Decrypt67(clear);
        var pokemon=new PK7();
        clear.AsSpan().CopyTo(pokemon.Data);
        pokemon.Data[0x58]=1;
        pokemon.Data[0xC8]=1;
        pokemon.RefreshChecksum();
        pokemon.Data.CopyTo(clear);
        PokeCrypto.Encrypt67(clear);
        clear.CopyTo(record);
        var original=save.Write().ToArray();
        var parsed=new AlolaSave(original);
        Assert.Equal(clear,parsed.Slot(parsed.Report.Pokemon.First()).Bytes);
        record[18]^=1;
        Assert.Throws<InvalidDataException>(()=>new AlolaSave(save.Write().ToArray()));
    }

    [Theory]
    [InlineData(GameVersion.SN,"Sun")]
    [InlineData(GameVersion.MN,"Moon")]
    [InlineData(GameVersion.US,"Ultra Sun")]
    [InlineData(GameVersion.UM,"Ultra Moon")]
    public void Main(GameVersion game,string name)
    {
        var data=Make(game);
        var id=Import(data);
        Assert.Equal(name,Save(id).Info.Display());
        Assert.Equal(game is GameVersion.SN or GameVersion.MN?302:403,lib.Analyze(Save(id)).Dex.Length);

        Assert.All(lib.ScanLegality(Save(id)),e=>Assert.NotEqual(LegalityStatus.Unavailable,e.Result.Status));
        Assert.Equal(name,Assert.Single(new SaveAtlas(lib.Current!.Saves).Games,g=>g.Owned).Title.Game);
        var slot=new SourceSlot(id,3,5);
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(slot),new Dictionary<string,string>{{"nickname","LEAF"},{"nature","3"}}));
        var edited=Save(id).WorkingBytes!;
        Assert.True(SaveUtil.TryGetSaveFile(edited.ToArray(),out var parsed));
        Assert.True(parsed!.ChecksumsValid);
        Assert.Equal("LEAF",parsed.GetBoxSlotAtIndex(2,4).Nickname);
        int signature=parsed is SAV7SM?0x6BB00:0x6C100;
        int start=parsed.GetBoxSlotOffset(2,4);
        for(int i=0;i<data.Length;i++)
            if(data[i]!=edited[i])Assert.True(i>=signature && i<signature+128 || i>=start && i<start+232 || i>=data.Length-0x1E6 && (i-(data.Length-0x1E6))%8<2);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        Assert.Equal(data,Save(id).WorkingBytes??Save(id).Bytes);
        var member=Deposit(id);
        Assert.Equal(2,lib.Analyze(Save(id)).Pokemon.Length);
        var afterDeposit=Save(id).WorkingBytes!.ToArray();
        afterDeposit[signature+90]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(afterDeposit));
        var plan=lib.PreviewTransfer(member,id,3,true);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        lib.Open(PathOf("test.dexarium"),false);
        lib.ExportWorking(id,PathOf("output"));
        Assert.Equal(3,adapter.Read(File.ReadAllBytes(PathOf("output"))).Pokemon.Length);
        Assert.Equal(data,Save(id).Bytes);
        var damaged=data.ToArray();
        damaged[signature]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(damaged));
        data[start+15]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(data));
        Assert.Throws<InvalidDataException>(()=>adapter.Read(data[..^1]));
    }

    [Theory]
    [InlineData(GameVersion.SN)]
    [InlineData(GameVersion.US)]
    public void TeamProtection(GameVersion game)
    {
        var raw=Make(game,team:true);
        var id=Import(raw);
        var before=File.ReadAllBytes(PathOf("test.dexarium"));
        Assert.Throws<InvalidOperationException>(()=>Deposit(id));
        Assert.Equal(before,File.ReadAllBytes(PathOf("test.dexarium")));
        Assert.Null(Save(id).WorkingBytes);
        var slot=new SourceSlot(id,0,1);
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(slot),new Dictionary<string,string>{{"level","32"}}));
        var working=Save(id).WorkingBytes!;
        Assert.True(SaveUtil.TryGetSaveFile(working.ToArray(),out var result));
        var parsed=Assert.IsAssignableFrom<SAV7>(result);
        Assert.True(parsed.ChecksumsValid);
        Assert.Equal(64,parsed.BoxLayout.TeamSlots[0]);
        Assert.Equal(32,parsed.GetPartySlotAtIndex(0).CurrentLevel);
        Assert.Equal(raw,Save(id).Bytes);
    }

    [Theory]
    [InlineData(151,33,0)]
    [InlineData(251,33,0)]
    [InlineData(172,146,0)]
    [InlineData(25,33,112)]
    public void RejectConsoleRestrictions(ushort species,ushort move,int item)
    {
        var source=Import(TransferTests.Second(true,species,move,item));
        var target=Import(Make(GameVersion.UM));
        var id=Deposit(source);
        var plan=lib.PreviewTransfer(id,target,1,vcLanguage:2);
        Assert.False(plan.Compatible);
        Assert.Equal("Bank",lib.Bank.Current(id).Kind);
        Assert.Null(Save(target).WorkingBytes);
    }

    [Fact]
    public void RejectLetsGoAndCosplay()
    {
        var p=new PK7{Species=25,Version=GameVersion.GP,EncryptionConstant=4321,PID=1234};
        p.RefreshChecksum();
        Assert.Throws<InvalidDataException>(()=>engine.InspectSeventh("pk7",p.Data[..232].ToArray()));
        var cosplay=new PK6{Species=25,Form=1,Version=GameVersion.OR,EncryptionConstant=4321,PID=1234};
        cosplay.RefreshChecksum();
        Assert.Throws<InvalidDataException>(()=>engine.PrepareSeventh(new("pk6",6),cosplay.Data[..232].ToArray(),Make(GameVersion.SN),false));
    }

    [Fact]
    public void Trade()
    {
        var a=Import(Make(GameVersion.SN,101,64));
        var b=Import(Make(GameVersion.UM,102,93));
        var plan=lib.PreviewTrade(new(a,0,1),new(b,0,1));
        Assert.Equal(65,plan.Left.Result.Species);
        Assert.Equal(94,plan.Right.Result.Species);
        lib.Trade(plan,true);
        Assert.Contains(lib.Analyze(Save(a)).Dex,e=>e.Species==94 && e.Owned);
        Assert.Contains(lib.Analyze(Save(b)).Dex,e=>e.Species==65 && e.Owned);
    }

    [Theory]
    [InlineData(1,"Red")]
    [InlineData(2,"Gold")]
    [InlineData(6,"X")]
    public void Migration(int generation,string title)
    {
        var raw=generation switch {
            1=>Fixture.Make(),2=>TransferTests.Second(),_=>GenerationSixTests.Make(GameVersion.X)
        };
        if(generation==1){raw[0x30C0+22+8]=33;Fixture.Checksum(raw);}
        var old=Import(raw);
        lib.Label(Save(old),title);
        var target=Import(Make(GameVersion.US));
        var member=Deposit(old);
        if(generation<3)Assert.False(lib.PreviewTransfer(member,target,1).Compatible);
        var preview=lib.PreviewTransfer(member,target,1,vcLanguage:generation<3?2:null);
        Assert.True(preview.Compatible,preview.Blocked);
        lib.Transfer(preview);
        Assert.Equal(preview.Digest,Digest.Hash(Save(target).WorkingBytes!));
        Assert.Throws<InvalidOperationException>(()=>lib.Transfer(preview));
        Assert.Equal(raw,Save(old).Bytes);
        var rep=lib.Bank.Representations.Single(r=>r.PokemonId==member && r.Format.Generation==7);
        Assert.Equal(generation,lib.Bank.Representations.Single(r=>r.Id==rep.ParentId).Format.Generation);
        var arrival=new PK7(lib.Bank.Binaries[rep.Sha256].ToArray());
        Assert.Equal(generation switch {1=>GameVersion.RD,2=>GameVersion.GD,_=>GameVersion.X},arrival.Version);
        Assert.False(lib.PreviewTransfer(Deposit(target),old,1).Compatible);
    }

    [Theory]
    [InlineData(803,0,0)]
    [InlineData(800,1,0)]
    [InlineData(6,1,0)]
    [InlineData(722,0,776)]
    public void Restricted(ushort species,byte form,int item)
    {
        var p=new PK7{Species=species,Version=GameVersion.US,Form=form,HeldItem=item,Move1=33,EncryptionConstant=321,PID=42};
        p.RefreshChecksum();
        Assert.Throws<InvalidDataException>(()=>engine.PrepareSeventh(new("pk7",7),p.Data[..232].ToArray(),Make(GameVersion.SN),false));
    }
}
