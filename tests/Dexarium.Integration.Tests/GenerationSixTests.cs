using Dexarium.Application;
using Dexarium.Presentation;
using Dexarium.Completion;
using Dexarium.SpriteCatalog;
using Dexarium.Domain;
using Dexarium.SaveAdapters;
using Dexarium.Engine;
using PKHeX.Core;

public class GenerationSixTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string file)=>Path.Combine(dir,file);
    readonly PkhexEngine engine=new();
    readonly GameBoy adapter;
    readonly Library lib;
    readonly Guid bank;
    public GenerationSixTests()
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
    [InlineData(0,"pk6")]
    [InlineData(0,"ek6")]
    [InlineData(3,"pk6")]
    [InlineData(3,"ek6")]
    public void Standalone(int box,string ext)
    {
        var bytes=Make(GameVersion.X);
        var report=adapter.Read(bytes);
        var slot=adapter.ReadSlot(bytes,report,report.Pokemon.First(m=>m.Box==box));
        var clear=engine.ExportSixth(slot.Format,slot.Bytes,false);
        var path=PathOf("test."+ext);
        File.WriteAllBytes(path,ext=="pk6"?clear:slot.Bytes);
        lib.DepositBatch([new(lib.Standalone(path))],bank);
        var r=Assert.Single(lib.Bank.Representations);
        var encrypted=lib.ExportBatch([r.Id],false,dir,true);
        Assert.Equal(slot.Bytes,File.ReadAllBytes(Directory.GetFiles(encrypted,"*.ek6").Single()));
        var folder=lib.ExportBatch([r.Id],true,dir);
        Assert.Equal(clear,File.ReadAllBytes(Directory.GetFiles(folder,"*.pk6").Single()));
        var edit=lib.EditBank(r.PokemonId);
        lib.AcceptEdit(lib.PreviewEdit(edit,new Dictionary<string,string>{{"level","35"}}));
        Assert.Equal(35,lib.Bank.Representations.Last().Attributes.Level);
        var corrupt=clear.ToArray();
        corrupt[42]^=1;
        Assert.Throws<InvalidDataException>(()=>engine.InspectSixth("pk6",corrupt));
        Assert.Throws<InvalidDataException>(()=>engine.InspectSixth("ek6",clear));
    }

    internal static byte[] Make(GameVersion game,ushort id=111,ushort species=650,int item=0)
    {
        SAV6 s=game is GameVersion.X or GameVersion.Y?new SAV6XY():new SAV6AO();
        s.Version=game;
        s.Language=2;
        s.OT="KALOS";
        s.TID16=id;
        s.BoxesUnlocked=30;
        s.Badges=3;
        var p=new PK6{Species=species,EncryptionConstant=1234567,PID=45678,Language=2,
            OriginalTrainerName="RED",Nickname="BUD",IsNicknamed=true,Move1=33,CurrentLevel=25,
            HeldItem=item,Version=game,TID16=123};
        p.RefreshAbility(0);
        p.ResetPartyStats();
        s.SetPartySlotAtIndex(p,0);
        s.SetPartySlotAtIndex(p,1);
        s.SetBoxSlotAtIndex(p,2,4);
        var bytes=s.Write().ToArray();
        BitConverter.GetBytes(0x42454546).CopyTo(bytes,bytes.Length-0x1F0);
        return bytes;
    }

    [Theory]
    [InlineData(GameVersion.X)]
    [InlineData(GameVersion.Y)]
    [InlineData(GameVersion.OR)]
    [InlineData(GameVersion.AS)]
    public void EmptySlotsWithMetadataSurviveWorkingSaveAndAcceptArrivals(GameVersion game)
    {
        SAV6 save=game is GameVersion.X or GameVersion.Y?new SAV6XY(Make(game)):new SAV6AO(Make(game));
        var empty=new PK6{EncryptionConstant=1234567,PID=4321};
        empty.RefreshChecksum();
        var bytes=new byte[232];
        empty.WriteDecryptedDataStored(bytes);
        PokeCrypto.Encrypt67(bytes);
        int offset=save.GetBoxSlotOffset(2,22);
        bytes.CopyTo(save.Data.Slice(offset,232));
        var original=save.Write().ToArray();
        var snapshot=original.ToArray();
        var parsed=new KalosSave(original);
        Assert.Equal(3,parsed.Report.Pokemon.Length);
        var output=parsed.Compose(Guid.NewGuid(),new Dictionary<SourceSlot,string>(),[],new Dictionary<SourceSlot,byte[]>());
        Assert.Equal(bytes,output.AsSpan(offset,232).ToArray());
        Assert.Equal(snapshot,original);
        parsed=new KalosSave(original);
        var member=parsed.Report.Pokemon.First(p=>p.Box>0);
        var incoming=parsed.Slot(member).Bytes;
        output=parsed.Compose(Guid.NewGuid(),new Dictionary<SourceSlot,string>(),[new Arrival(3,incoming,23)],new Dictionary<SourceSlot,byte[]>());
        Assert.Equal(4,new KalosSave(output).Report.Pokemon.Length);
        Assert.Equal(incoming,output.AsSpan(offset,232).ToArray());
        Assert.Equal(snapshot,original);
    }

    [Fact]
    public void YPartyWithStringPaddingPreservesEncryptedRecord()
    {
        var save=new SAV6XY(Make(GameVersion.Y));
        var record=save.Data.Slice(save.GetPartyOffset(0),260);
        var clear=record.ToArray();
        PokeCrypto.Decrypt67(clear);
        var pokemon=new PK6();
        clear.AsSpan().CopyTo(pokemon.Data);
        pokemon.Data[0x58]=1;
        pokemon.Data[0xC8]=1;
        pokemon.RefreshChecksum();
        pokemon.Data.CopyTo(clear);
        PokeCrypto.Encrypt67(clear);
        clear.CopyTo(record);
        var original=save.Write().ToArray();
        var parsed=new KalosSave(original);
        Assert.Equal(clear,parsed.Slot(parsed.Report.Pokemon.First()).Bytes);
        record[18]^=1;
        Assert.Throws<InvalidDataException>(()=>new KalosSave(save.Write().ToArray()));
    }

    [Theory]
    [InlineData(GameVersion.X,"X")]
    [InlineData(GameVersion.Y,"Y")]
    [InlineData(GameVersion.OR,"Omega Ruby")]
    [InlineData(GameVersion.AS,"Alpha Sapphire")]
    public void Main(GameVersion game,string name)
    {
        var data=Make(game);
        var id=Import(data);
        Assert.Equal(name,Save(id).Info.Display());
        Assert.Equal(721,lib.Analyze(Save(id)).Dex.Length);
        Assert.Equal(3,lib.Analyze(Save(id)).Badges);
        Assert.All(lib.ScanLegality(Save(id)),e=>Assert.NotEqual(LegalityStatus.Unavailable,e.Result.Status));
        Assert.Equal(name,Assert.Single(new SaveAtlas(lib.Current!.Saves).Games,g=>g.Owned).Title.Game);
        var slot=new SourceSlot(id,3,5);
        lib.AcceptEdit(lib.PreviewEdit(lib.EditSlot(slot),new Dictionary<string,string>{{"nickname","LEAF"},{"nature","3"}}));
        var edited=Save(id).WorkingBytes!;
        Assert.True(SaveUtil.TryGetSaveFile(edited,out var parsed));
        Assert.True(parsed!.ChecksumsValid);
        Assert.Equal("LEAF",parsed.GetBoxSlotAtIndex(2,4).Nickname);
        int start=parsed.GetBoxSlotOffset(2,4);
        for(int i=0;i<data.Length;i++)
            if(data[i]!=edited[i])Assert.True(i>=start && i<start+232 || i>=data.Length-0x1E6 && (i-(data.Length-0x1E6))%8<2);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        Assert.Equal(data,Save(id).WorkingBytes??Save(id).Bytes);
        var member=Deposit(id);
        Assert.Equal(2,lib.Analyze(Save(id)).Pokemon.Length);
        var plan=lib.PreviewTransfer(member,id,3,true);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        lib.Open(PathOf("test.dexarium"),false);
        lib.ExportWorking(id,PathOf("output"));
        Assert.Equal(3,adapter.Read(File.ReadAllBytes(PathOf("output"))).Pokemon.Length);
        Assert.Equal(data,Save(id).Bytes);
        data[0x14212]^=1;
        Assert.Throws<InvalidDataException>(()=>adapter.Read(data));
        Assert.Throws<InvalidDataException>(()=>adapter.Read(data[..^1]));
    }

    [Fact]
    public void TradeAndRegistration()
    {
        var a=Import(Make(GameVersion.X,101,682,647));
        var b=Import(Make(GameVersion.OR,102,684,646));
        var plan=lib.PreviewTrade(new(a,0,1),new(b,0,1));
        Assert.Equal(683,plan.Left.Result.Species);
        Assert.Equal(685,plan.Right.Result.Species);
        lib.Trade(plan,true);
        Assert.True(lib.Analyze(Save(a)).Dex[684].Owned);
        Assert.True(lib.Analyze(Save(b)).Dex[682].Owned);
        Assert.Null(plan.Left.Result.Observations!.HeldItem);
    }

    [Theory]
    [InlineData(6,1,0,33)]
    [InlineData(720,1,0,33)]
    [InlineData(650,0,752,33)]
    [InlineData(650,0,0,618)]
    public void RejectIncompatibleXY(ushort species,byte form,int item,ushort move)
    {
        var p=new PK6{Species=species,Form=form,HeldItem=item,Move1=move,Version=GameVersion.OR,
            Language=2,Nickname="BUD",OriginalTrainerName="RED",EncryptionConstant=1234,PID=4321};
        p.RefreshAbility(0);
        p.RefreshChecksum();
        var bytes=p.Data[..232].ToArray();
        var target=Make(GameVersion.X);
        var hash=Digest.Hash(target);
        Assert.Throws<InvalidDataException>(()=>engine.PrepareSixth(new("pk6",6),bytes,target,false));
        Assert.Equal(hash,Digest.Hash(target));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Migration(bool named)
    {
        var five=new SAV5BW(GenerationFiveTests.Make("Black"));
        var entity=five.GetBoxSlotAtIndex(2,4);
        entity.Nickname=named?"OTTER":"OSHAWOTT";
        entity.IsNicknamed=named;
        five.SetBoxSlotAtIndex(entity,2,4);
        var raw=five.Write().ToArray();
        var old=Import(raw);
        var target=Import(Make(GameVersion.Y));
        var member=Deposit(old);
        var preview=lib.PreviewTransfer(member,target,1);
        Assert.True(preview.Compatible,preview.Blocked);
        Assert.Throws<InvalidOperationException>(()=>lib.Transfer(preview with {Digest="changed"}));
        lib.Transfer(preview);
        Assert.Equal(preview.Digest,Digest.Hash(Save(target).WorkingBytes!));
        Assert.Throws<InvalidOperationException>(()=>lib.Transfer(preview));
        Assert.Equal(raw,Save(old).Bytes);
        var arrived=Assert.Single(lib.Analyze(Save(target)).Pokemon,m=>m.Species==501);
        Assert.Equal(named?"OTTER":"Oshawott",arrived.Nickname);
        Assert.Contains(lib.Bank.Representations,r=>r.PokemonId==member && r.Format.Generation==5);
        Assert.Contains(lib.Bank.Representations,r=>r.PokemonId==member && r.Format.Generation==6);
        Assert.False(lib.PreviewTransfer(Deposit(target),old,1).Compatible);
    }
}
