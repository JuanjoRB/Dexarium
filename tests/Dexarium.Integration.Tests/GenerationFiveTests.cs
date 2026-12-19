using Dexarium.Application;
using Dexarium.Presentation;
using Dexarium.Completion;
using Dexarium.SpriteCatalog;
using Dexarium.Domain;
using Dexarium.SaveAdapters;
using Dexarium.Engine;
using PKHeX.Core;

public class GenerationFiveTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string file)=>Path.Combine(dir,file);
    readonly PkhexEngine engine=new();
    readonly GameBoy adapter;
    readonly Library lib;
    readonly Guid bank;
    public GenerationFiveTests()
    {
        adapter=new(engine,Registry.Default);
        lib=new(Fixture.Store,adapter,engine);
        lib.Open(PathOf("test.dexarium"),true);
        bank=lib.CreateBox("Transfers");
    }
    public void Dispose()=>Directory.Delete(dir,true);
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

    internal static byte[] Make(string game,bool wrapper=false,ushort trainer=123,ushort species=501,byte form=0)
    {
        var raw=new byte[524288];
        SAV5 s=game.EndsWith('2')?new SAV5B2W2(raw):new SAV5BW(raw);
        s.Version=game switch {"Black"=>GameVersion.B,"White"=>GameVersion.W,"Black 2"=>GameVersion.B2,_=>GameVersion.W2};
        s.Language=2;
        s.OT="TRAINER";
        s.TID16=trainer;
        s.Misc.Badges=5;
        s.BoxesUnlocked=8;
        var p=new PK5 {Species=species,Nickname="OTTER",OriginalTrainerName="RED",TID16=123,
            PID=12345,CurrentLevel=25,Move1=33,Language=2,Version=s.Version,Form=form};
        p.RefreshAbility(0);
        p.ResetPartyStats();
        s.SetPartySlotAtIndex(p,0);
        s.SetBoxSlotAtIndex(p,2,4);
        raw=s.Write().ToArray();
        raw.AsSpan(0x30000).Fill(0x77);
        return wrapper?[..raw,..Enumerable.Repeat((byte)42,106),.."|-DESMUME SAVE-|"u8]:raw;
    }

    [Theory]
    [InlineData("Black")]
    [InlineData("White")]
    [InlineData("Black 2")]
    [InlineData("White 2")]
    public void EmptyMetadataAndStringPaddingPreserveSaveBytes(string game)
    {
        SAV5 save=game.EndsWith('2')?new SAV5B2W2(Make(game)):new SAV5BW(Make(game));
        var party=save.Data.Slice(save.GetPartyOffset(0),220);
        var partyBytes=party.ToArray();
        PokeCrypto.Decrypt45(partyBytes);
        var pokemon=new PK5();
        partyBytes.AsSpan().CopyTo(pokemon.Data);
        pokemon.Data[0x64]=1;
        pokemon.RefreshChecksum();
        pokemon.WriteDecryptedDataParty(partyBytes);
        PokeCrypto.Encrypt45(partyBytes);
        partyBytes.CopyTo(party);
        var empty=new PK5{PID=1234567};
        empty.RefreshChecksum();
        var blank=new byte[136];empty.WriteDecryptedDataStored(blank);PokeCrypto.Encrypt45(blank);
        int offset=save.GetBoxSlotOffset(2,22);
        blank.CopyTo(save.Data.Slice(offset,136));
        var original=save.Write().ToArray();
        var snapshot=original.ToArray();
        var parsed=SparseSave.Open(original);
        Assert.Equal(2,parsed.Report.Pokemon.Length);
        Assert.Equal(partyBytes,parsed.Slot(parsed.Report.Pokemon.First(p=>p.Box==0)).Bytes);
        var output=parsed.Compose(Guid.NewGuid(),new Dictionary<SourceSlot,string>(),[],new Dictionary<SourceSlot,byte[]>());
        Assert.Equal(blank,output.AsSpan(offset,136).ToArray());
        Assert.Equal(snapshot,original);
        var incoming=parsed.Slot(parsed.Report.Pokemon.First(p=>p.Box>0)).Bytes;
        output=parsed.Compose(Guid.NewGuid(),new Dictionary<SourceSlot,string>(),
            [new Arrival(3,incoming,23)],new Dictionary<SourceSlot,byte[]>());
        Assert.Equal(3,SparseSave.Open(output).Report.Pokemon.Length);
        Assert.Equal(snapshot,original);
        // Corrupt only the record, then recompute save checksums.
        save.Data[offset+20]^=1;
        Assert.Throws<InvalidDataException>(()=>SparseSave.Open(save.Write().ToArray()));
    }

    [Theory]
    [InlineData("Black")]
    [InlineData("White")]
    [InlineData("Black 2")]
    [InlineData("White 2")]
    public void Preservation(string game)
    {
        var bytes=Make(game,true);
        File.WriteAllBytes(PathOf("file.dsv"),bytes);
        lib.Import(PathOf("file.dsv"));
        var save=Assert.Single(lib.Current!.Saves);
        var id=save.Info.Id;
        Assert.Equal(game,save.Info.Display());
        Assert.Equal(5,lib.Analyze(save).Badges);
        Assert.Equal(649,lib.Analyze(save).Dex.Length);
        Assert.True(lib.Analyze(save).Dex[500].Owned);
        Assert.Equal(9,adapter.Storage(save).Length);
        var scan=lib.ScanLegality(save);
        Assert.Equal(2,scan.Length);
        Assert.All(scan,v=>Assert.NotEqual(LegalityStatus.Unavailable,v.Result.Status));
        var slot=new SourceSlot(id,3,5);
        var draft=lib.EditSlot(slot);
        lib.AcceptEdit(lib.PreviewEdit(draft,new Dictionary<string,string>{{"nickname","FOAM"},{"nature","3"},{"hidden","1"}}));
        var edited=Save(id).WorkingBytes!;
        Assert.True(SaveUtil.TryGetSaveFile(edited,out var parsed));
        Assert.True(parsed!.ChecksumsValid);
        var boxed=(PK5)parsed.GetBoxSlotAtIndex(2,4);
        Assert.Equal("FOAM",boxed.Nickname);
        Assert.Equal(3,(int)boxed.Nature);
        Assert.True(boxed.HiddenAbility);
        int table=game.EndsWith('2')?0x25f00:0x23f00;
        int crc=table+(game.EndsWith('2')?0xa2:0x9a);
        for(int i=0;i<bytes.Length;i++)
            if(bytes[i]!=edited[i])Assert.True(i is >=0x2620 and <0x26a8 or 0x33f2 or 0x33f3 ||
                i==table+6 || i==table+7 || i==crc || i==crc+1,$"Unexpected write {i:X}");
        lib.AcceptEdit(lib.PreviewUndo(lib.EditSlot(slot)));
        Assert.Equal(bytes,Save(id).WorkingBytes??Save(id).Bytes);
        var member=Deposit(id);
        Assert.Single(lib.Analyze(Save(id)).Pokemon);
        var plan=lib.PreviewTransfer(member,id,3,true);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        lib.Open(PathOf("test.dexarium"),false);
        lib.ExportWorking(id,PathOf("working.dsv"));
        var output=File.ReadAllBytes(PathOf("working.dsv"));
        Assert.Equal(bytes,Save(id).Bytes);
        Assert.Equal(bytes[0x26000..],output[0x26000..]);
        Assert.Equal(1,adapter.Read(output).Pokemon.Last().Slot);
        var atlas=new SaveAtlas(lib.Current!.Saves);
        Assert.Equal(game,Assert.Single(atlas.Games,g=>g.Owned).Title.Game);
    }

    [Theory]
    [InlineData(0,"pk5")]
    [InlineData(0,"ek5")]
    [InlineData(3,"pk5")]
    [InlineData(3,"ek5")]
    public void Standalone(int box,string ext)
    {
        var bytes=Make("White");
        var report=adapter.Read(bytes);
        var slot=adapter.ReadSlot(bytes,report,report.Pokemon.Single(m=>m.Box==box));
        var clear=engine.ExportFifth(slot.Format,slot.Bytes);
        var path=PathOf("test."+ext);
        File.WriteAllBytes(path,ext=="pk5"?clear:slot.Bytes);
        lib.DepositBatch([new(lib.Standalone(path))],bank);
        var r=Assert.Single(lib.Bank.Representations);
        var encrypted=lib.ExportBatch([r.Id],false,dir,true);
        Assert.Equal(slot.Bytes,File.ReadAllBytes(Directory.GetFiles(encrypted,"*.ek5").Single()));
        var folder=lib.ExportBatch([r.Id],true,dir);
        Assert.Equal(clear,File.ReadAllBytes(Directory.GetFiles(folder,"*.pk5").Single()));
        var preview=lib.PreviewEdit(lib.EditBank(r.PokemonId),new Dictionary<string,string>{{"level","35"}});
        lib.AcceptEdit(preview);
        Assert.NotEqual(LegalityStatus.Unavailable,lib.PreviewFix(r.PokemonId,Repair.Moves).Before.Status);
        lib.AcceptEdit(lib.PreviewUndo(lib.EditBank(r.PokemonId)));
        clear[40]^=1;
        Assert.Throws<InvalidDataException>(()=>engine.InspectFifth("pk5",clear));
    }

    [Fact]
    public void TransferAndForms()
    {
        var from=Import(Make("White 2",species:641,form:1),"White 2");
        var bw=Import(Make("Black",trainer:222),"Black");
        var sequel=Import(Make("Black 2",trainer:333),"Black 2");
        var member=Deposit(from);
        Assert.False(lib.PreviewTransfer(member,bw,1).Compatible);
        var plan=lib.PreviewTransfer(member,sequel,0);
        Assert.True(plan.Compatible,plan.Blocked);
        lib.Transfer(plan);
        Assert.Equal(2,lib.Analyze(Save(sequel)).Pokemon.Count(m=>m.Box==0));
        var common=Deposit(bw);
        lib.Transfer(lib.PreviewTransfer(common,from,1));
        Assert.Equal(501,lib.Analyze(Save(from)).Pokemon.Single(m=>m.Box==1).Species);
    }

    [Fact]
    public void Migration()
    {
        var source=Import(GenerationFourTests.Make("Diamond"),"Diamond");
        var target=Import(Make("Black"),"Black");
        var member=Deposit(source);
        var original=lib.Bank.Representations.Single(x=>x.PokemonId==member);
        var plan=lib.PreviewTransfer(member,target,1);
        Assert.True(plan.Compatible,plan.Blocked);
        Assert.Contains("Poké Transfer",plan.Warning);
        lib.Transfer(plan);
        var rep=lib.Bank.Representations.Single(x=>x.ParentId==original.Id);
        var result=new PK5(engine.ExportFifth(rep.Format.Id,lib.Bank.Binaries[rep.Sha256]));
        Assert.Equal(30001,result.MetLocation);
        Assert.Equal(393,result.Species);
        Assert.Equal(original.Sha256,Digest.Hash(lib.Bank.Binaries[original.Sha256]));
        lib.MoveFromSave([member],bank);
        Assert.False(lib.PreviewTransfer(member,source,1).Compatible);
    }

    [Fact]
    public void CorruptionAndRollback()
    {
        var raw=Make("White",true);
        foreach(var index in new[]{0x420,0x13f2,0x23f02,0x23f9a,raw.Length-1})
        {
            var bad=raw.ToArray();
            bad[index]^=1;
            Assert.Throws<InvalidDataException>(()=>adapter.Read(bad));
        }
        var id=Import(raw,"White");
        var before=File.ReadAllBytes(PathOf("test.dexarium"));
        var last=lib.WorkingSource(id).Single(x=>x.Source!.Box==0);
        Assert.Throws<InvalidOperationException>(()=>lib.MoveFromSave([last.Capture!.Value],bank));
        Assert.Equal(before,File.ReadAllBytes(PathOf("test.dexarium")));
    }

    [Theory]
    [InlineData(57,0,false)]
    [InlineData(33,1,false)]
    [InlineData(33,0,true)]
    public void MigrationNeverSilentlyStripsData(ushort move,int item,bool egg)
    {
        var p=new PK4{Species=25,Move1=move,HeldItem=item,IsEgg=egg,PID=12345,Language=2,Version=GameVersion.D};
        p.RefreshChecksum();
        var raw=new byte[136];
        p.WriteEncryptedDataStored(raw);
        var before=raw.ToArray();
        Assert.Throws<InvalidDataException>(()=>engine.PrepareFifth(new("ds-box",4),raw,"ds-white",false));
        Assert.Equal(before,raw);
    }

    [Fact]
    public void CollectionCountsSpeciesOnceAcrossSaveAndBank()
    {
        var id=Import(Make("Black 2"),"Black 2");
        Deposit(id);
        var vm=new Workspace(lib,new Kanto(),new Catalog());
        vm.Open(PathOf("test.dexarium"),false);
        var row=vm.CollectionDex(DexMode.National).Filter().Single(r=>r.Species.Number==501);
        Assert.True(row.Owned && row.Registered);
        Assert.Equal(2,row.Copies.Length);
        Assert.Equal(1,vm.CollectionDex(DexMode.National).Overall.Owned);
        Assert.Equal("Oshawott",row.Species.Name);
    }

    [Fact]
    public void LockedBoxesAndFusedKyuremAreProtected()
    {
        var id=Import(Make("White 2",species:646,form:1),"White 2");
        Assert.DoesNotContain(adapter.Storage(Save(id)),s=>s.Box>8);
        var before=File.ReadAllBytes(PathOf("test.dexarium"));
        Assert.Throws<InvalidDataException>(()=>Deposit(id));
        Assert.Equal(before,File.ReadAllBytes(PathOf("test.dexarium")));
    }
}
