using System.Text.Json;
using Dexarium.Domain;

public partial class UniversalPreservationTests : IDisposable
{
    sealed class InterruptedCatalog : ICatalog
    {
        public byte[] Build(Collection collection)=>throw new IOException("Synthetic interruption before publication");
    }
    readonly string directory=Directory.CreateTempSubdirectory().FullName;
    string PathOf(string name)=>Path.Combine(directory,name);
    public void Dispose()=>Directory.Delete(directory,true);
    static UniversalContext Context(string format,int generation)=>new("test/"+format,1,format,null,generation);
    static UniversalField[] Fields()=>[
        new("training.attack",UniversalValue.Of(65535),UniversalValue.Of(252),"UserSelected",
            "The destination stores training differently. The original training remains in the archive."),
        new("nature",UniversalValue.Missing(),UniversalValue.Of("Hardy"),"Generated",
            "The source has no personality nature. The generated destination value is recorded separately.")];

    static (Collection Collection,PokemonRepresentation Original,PokemonRepresentation Derived) Make(
        int generation=3,string policy=UniversalPreservation.Policy)
    {
        var collection=new Collection(Guid.NewGuid(),[]);
        var graph=collection.Data!;
        var member=graph.Acquire(new("test-source",generation),[1,2,3],new("25"));
        var original=graph.Representations.Single();
        var target=new EntityFormat("test-target",7);
        var trainer=new UniversalTrainer(original.Id,"OTHER",123,generation<3?null:456,"test/raw","010203");
        var attributes=UniversalPreservation.Prepare(graph,original.Id,target,[4,5,6],new("25"),
            Context(original.Format.Id,generation),Context(target.Id,7),trainer,Fields(),"PKHeX.Core 26.12.2",policy);
        Assert.Single(graph.Representations); // Preparation must not attach or move anything.
        var derived=graph.Attach(member.Id,original.Id,"Converted",target,[4,5,6],attributes);
        return (collection,original,derived);
    }

    static void SetRecord(CollectionData graph,PokemonRepresentation rep,UniversalRecord record,bool reseal=false)
    {
        if(reseal)record=record with {Integrity=Digest.Hash(JsonSerializer.SerializeToUtf8Bytes(record with {Integrity=""}))};
        var additional=new Dictionary<string,JsonElement>(rep.Attributes.Additional!)
            {[UniversalPreservation.Key]=JsonSerializer.SerializeToElement(record)};
        graph.Representations[graph.Representations.FindIndex(r=>r.Id==rep.Id)]=rep with {
            Attributes=rep.Attributes with {Additional=additional}};
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)]
    [InlineData(5)] [InlineData(6)] [InlineData(7)]
    public void OpaquePreservationRoundTripIsNotGenerationConversion(int generation)
    {
        var (collection,original,derived)=Make(generation);
        var graph=collection.Data!;
        var before=JsonSerializer.Serialize(graph);
        Fixture.Store.Publish(PathOf("roundtrip.dexarium"),collection,null);
        var reopened=Fixture.Store.Open(PathOf("roundtrip.dexarium"));
        Assert.Equal(2,reopened.Version);
        Assert.Equal(before,JsonSerializer.Serialize(reopened.Data));
        var record=UniversalPreservation.Read(reopened.Data!.Representations.Last())!;
        Assert.Equal(original.PokemonId,record.Pokemon);
        Assert.Equal(original.Id,record.Original);
        Assert.Equal(derived.ParentId,record.Parent);
        Assert.Equal(generation<3?(int?)null:456,record.Trainer.Sid);
        Assert.Equal("010203",record.Trainer.RawNameHex);
        Assert.Equal(new byte[]{1,2,3},reopened.Data.Binaries[original.Sha256]);
        Assert.Equal(2,reopened.Data.Binaries.Count);
        Assert.Equal(record.ResultHash,derived.Sha256);
    }

    [Fact]
    public void PreparationIsDeterministicAndCancellationDoesNotPublish()
    {
        var (collection,original,derived)=Make();
        var graph=collection.Data!;
        var record=UniversalPreservation.Read(derived)!;
        var attributes=UniversalPreservation.Prepare(graph,original.Id,derived.Format,[4,5,6],new("25"),
            record.From,record.To,record.Trainer,record.Fields,record.Engine);
        Assert.Equal(derived.Attributes.Additional![UniversalPreservation.Key].GetRawText(),
            attributes.Additional![UniversalPreservation.Key].GetRawText());
        Fixture.Store.Publish(PathOf("cancel.dexarium"),collection,null);
        var before=File.ReadAllBytes(PathOf("cancel.dexarium"));
        var count=graph.History.Count;
        var plan=UniversalPreservation.Reconcile(graph,derived.Id,derived.Id,
            new Dictionary<string,UniversalValue>{{"training.attack",UniversalValue.Of(252)},{"nature",UniversalValue.Of("Hardy")}});
        Assert.False(plan.NeedsDecisions);
        Assert.Equal(65535,plan.Unchanged["training.attack"].Value!.Value.GetInt32());
        Assert.False(plan.Unchanged["nature"].Present);
        Assert.Equal(count,graph.History.Count);
        Assert.Equal(before,File.ReadAllBytes(PathOf("cancel.dexarium")));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void IntermediateChangesAreExplicitConflicts(bool deleted)
    {
        var (collection,_,derived)=Make();
        var graph=collection.Data!;
        var edit=graph.Attach(derived.PokemonId,derived.Id,"Edited",derived.Format,[9,5,6],new("25"));
        var current=new Dictionary<string,UniversalValue>{{"nature",UniversalValue.Of("Hardy")}};
        if(!deleted)current.Add("training.attack",UniversalValue.Of(100));
        var before=JsonSerializer.Serialize(graph);
        var result=UniversalPreservation.Reconcile(graph,derived.Id,edit.Id,current);
        Assert.True(result.NeedsDecisions);
        var conflict=Assert.Single(result.Conflicts);
        Assert.Equal("training.attack",conflict.Key);
        Assert.Equal(65535,conflict.Remembered.Value!.Value.GetInt32());
        Assert.Equal(!deleted,conflict.Current.Present);
        Assert.Contains("changed after conversion",conflict.Explanation);
        Assert.Contains("Choose which value",conflict.Explanation);
        Assert.Contains("Cancelling leaves",conflict.Explanation);
        Assert.False(result.Unchanged.ContainsKey("training.attack"));
        Assert.Equal(before,JsonSerializer.Serialize(graph));
    }

    [Theory]
    [InlineData("seal")] [InlineData("parent")] [InlineData("original")]
    [InlineData("pokemon")] [InlineData("context")] [InlineData("payload")]
    [InlineData("fields")] [InlineData("schema")]
    public void DamagedOrDetachedRecordsAreRejected(string damage)
    {
        var (collection,_,rep)=Make();
        var graph=collection.Data!;
        var record=UniversalPreservation.Read(rep)!;
        record=damage switch {
            "seal"=>record with {Engine="changed"},
            "parent"=>record with {Parent=Guid.NewGuid()},
            "original"=>record with {OriginalHash=new string('A',64)},
            "pokemon"=>record with {Pokemon=Guid.NewGuid()},
            "context"=>record with {To=record.To with {Format="wrong"}},
            "fields"=>record with {Fields=[record.Fields[0],record.Fields[0]]},
            "schema"=>record with {Schema=2},_=>record};
        SetRecord(graph,rep,record,damage!="seal");
        if(damage=="payload")graph.Binaries[rep.Sha256][0]^=1;
        Assert.Throws<InvalidDataException>(()=>Fixture.Store.Publish(PathOf("bad.dexarium"),collection,null));
        Assert.False(File.Exists(PathOf("bad.dexarium")));
    }

    [Fact]
    public void UnknownPolicyAndExtensionsRemainRecoverableWithoutExecuting()
    {
        var (collection,_,rep)=Make(policy:"future-policy/2");
        var graph=collection.Data!;
        Dictionary<string,JsonElement> extra()=>new(){["future"]=JsonSerializer.SerializeToElement(new{opaque=new[]{1,2,3}})};
        var record=UniversalPreservation.Read(rep)!;
        record=record with {Additional=extra(),To=record.To with {Additional=extra()},
            Trainer=record.Trainer with {Additional=extra()},Fields=[record.Fields[0] with {Additional=extra()},record.Fields[1]]};
        SetRecord(graph,rep,record,true);
        Fixture.Store.Publish(PathOf("future.dexarium"),collection,null);
        var reopened=Fixture.Store.Open(PathOf("future.dexarium")).Data!;
        var restored=UniversalPreservation.Read(reopened.Representations.Last())!;
        Assert.Equal(3,restored.Additional!["future"].GetProperty("opaque")[2].GetInt32());
        Assert.NotNull(restored.To.Additional);
        Assert.NotNull(restored.Trainer.Additional);
        Assert.NotNull(restored.Fields[0].Additional);
        Assert.Throws<NotSupportedException>(()=>UniversalPreservation.Reconcile(reopened,rep.Id,rep.Id,new Dictionary<string,UniversalValue>()));
    }

    [Fact]
    public void MissingEvidenceAndUnrelatedIdentitiesCannotRestore()
    {
        var (collection,original,rep)=Make();
        var graph=collection.Data!;
        var other=graph.Acquire(original.Format,[1,2,3],new("25"));
        Assert.NotEqual(original.PokemonId,other.Id);
        Assert.Throws<InvalidDataException>(()=>UniversalPreservation.Reconcile(graph,rep.Id,other.Preferred,new Dictionary<string,UniversalValue>()));
        Assert.Throws<InvalidDataException>(()=>UniversalPreservation.Reconcile(graph,original.Id,original.Id,new Dictionary<string,UniversalValue>()));
        graph.Binaries.Remove(original.Sha256);
        Assert.Throws<InvalidDataException>(()=>UniversalPreservation.Reconcile(graph,rep.Id,rep.Id,new Dictionary<string,UniversalValue>()));
    }

    [Fact]
    public void ExistingEnvelopeIsImmutableAndLegacyV2NeedsNoMigration()
    {
        var (collection,_,rep)=Make();
        var path=PathOf("immutable.dexarium");
        Fixture.Store.Publish(path,collection,null);
        var before=File.ReadAllBytes(path);
        var revised=Fixture.Store.Open(path);
        var record=UniversalPreservation.Read(rep)!;
        SetRecord(revised.Data!,rep,record with {Engine="another-engine"},true);
        Assert.Throws<InvalidDataException>(()=>Fixture.Store.Publish(path,revised,Digest.Hash(before)));
        Assert.Equal(before,File.ReadAllBytes(path));
        var legacy=new Collection(Guid.NewGuid(),[]);
        legacy.Data!.Acquire(new("opaque",3),[2],new());
        Fixture.Store.Publish(PathOf("legacy.dexarium"),legacy,null);
        var old=File.ReadAllBytes(PathOf("legacy.dexarium"));
        var loaded=Fixture.Store.Open(PathOf("legacy.dexarium"));
        Assert.False(UniversalPreservation.HasRecord(loaded.Data!.Representations.Single()));
        Assert.Empty(loaded.Data.Migrations);
        Assert.Equal(old,File.ReadAllBytes(PathOf("legacy.dexarium")));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)]
    public void GeneratedSecretIdCannotBecomeOriginalTrainerEvidence(int generation)
    {
        var (collection,original,derived)=Make(generation);
        var graph=collection.Data!;
        var record=UniversalPreservation.Read(derived)!;
        var before=JsonSerializer.Serialize(graph);
        Assert.Throws<InvalidDataException>(()=>UniversalPreservation.Prepare(graph,original.Id,derived.Format,
            [7,8,9],new("25"),record.From,record.To,record.Trainer with {Sid=123},Fields(),record.Engine));
        Assert.Equal(before,JsonSerializer.Serialize(graph));
    }

    [Fact]
    public void PresentNullIsNotAnAbsentField()
    {
        var (collection,original,derived)=Make();
        var graph=collection.Data!;
        var record=UniversalPreservation.Read(derived)!;
        var fields=new[]{new UniversalField("optional",UniversalValue.Of("remembered"),UniversalValue.Of<string?>(null),
            "Source","This source value has no destination field and remains in the archive.")};
        var attributes=UniversalPreservation.Prepare(graph,original.Id,derived.Format,[7,8,9],new("25"),
            record.From,record.To,record.Trainer,fields,record.Engine);
        var converted=graph.Attach(original.PokemonId,original.Id,"Converted",derived.Format,[7,8,9],attributes);
        Assert.True(UniversalPreservation.Reconcile(graph,converted.Id,converted.Id,new Dictionary<string,UniversalValue>()).NeedsDecisions);
        Assert.False(UniversalPreservation.Reconcile(graph,converted.Id,converted.Id,
            new Dictionary<string,UniversalValue>{{"optional",UniversalValue.Of<string?>(null)}}).NeedsDecisions);
    }

    [Fact]
    public void InterruptedUpdateRetainsCurrentRecoveryAndOriginalSave()
    {
        var (collection,_,_)=Make();
        var raw=Fixture.Make();
        var original=new Original(new(Guid.NewGuid(),"synthetic.sav","Red","gb-rb","RED",258,Digest.Hash(raw)),raw);
        collection=collection with {Saves=[original]};
        var path=PathOf("recovery.dexarium");
        Fixture.Store.Publish(path,collection,null);
        collection.Data!.AddBox("Before",2);
        Fixture.Store.Publish(path,collection,Digest.Hash(File.ReadAllBytes(path)));
        var before=File.ReadAllBytes(path);
        var recovery=PathOf("recovery.previous.dexarium");
        var backup=File.ReadAllBytes(recovery);
        var next=Fixture.Store.Open(path);
        next.Data!.AddBox("Interrupted",2);
        Assert.Throws<IOException>(()=>new Dexarium.Archive.ZipStore(new InterruptedCatalog()).Publish(path,next,Digest.Hash(before)));
        Assert.Equal(before,File.ReadAllBytes(path));
        Assert.Equal(backup,File.ReadAllBytes(recovery));
        Assert.Equal(raw,Assert.Single(Fixture.Store.Open(path).Saves).Bytes);
        Assert.Equal(raw,Assert.Single(Fixture.Store.Open(recovery).Saves).Bytes);
        Assert.Empty(Directory.GetFiles(directory,"*.tmp"));
        Assert.NotNull(UniversalPreservation.Read(Fixture.Store.Open(path).Data!.Representations.Last()));
    }

    [Fact]
    public void PinnedEngineCannotEncodeUltraMoonOriginInGenerationThree()
    {
        var pokemon=new PKHeX.Core.PK3{Version=PKHeX.Core.GameVersion.UM};
        Assert.Equal(new Version(26,12,2,0),typeof(PKHeX.Core.PKM).Assembly.GetName().Version);
        Assert.Equal(PKHeX.Core.GameVersion.S,pokemon.Version);
        Assert.NotEqual(PKHeX.Core.GameVersion.UM,pokemon.Version);
    }

    [Fact]
    public void UnknownValueExtensionChangesRequireAChoice()
    {
        var (collection,_,rep)=Make();
        var graph=collection.Data!;
        var record=UniversalPreservation.Read(rep)!;
        var field=record.Fields[0];
        var projected=field.After with {Additional=new(){["future"]=JsonSerializer.SerializeToElement(1)}};
        record=record with {Fields=[field with {After=projected}]};
        SetRecord(graph,rep,record,true);
        var current=new Dictionary<string,UniversalValue>{{field.Key,projected with {
            Additional=new(){["future"]=JsonSerializer.SerializeToElement(2)}}}};
        var result=UniversalPreservation.Reconcile(graph,rep.Id,rep.Id,current);
        Assert.Single(result.Conflicts);
        Assert.Empty(result.Unchanged);
    }

    [Fact]
    public void UnknownMetadataSurvivesConversionAndEditWithoutCopyingBoundEnvelope()
    {
        var (collection,original,derived)=Make();var graph=collection.Data!;
        var extra=JsonSerializer.SerializeToElement(new{opaque=new[]{0,13,245}});
        graph.Representations[0]=original with {Attributes=original.Attributes with {Additional=new(){["futureTrait"]=extra}}};
        var record=UniversalPreservation.Read(derived)!;
        var attributes=UniversalPreservation.Prepare(graph,original.Id,derived.Format,[7,8,9],new("25"),
            record.From,record.To,record.Trainer,record.Fields,record.Engine);
        var converted=graph.Attach(original.PokemonId,original.Id,"Converted",derived.Format,[7,8,9],attributes);
        var edited=graph.Attach(original.PokemonId,converted.Id,"Edited",converted.Format,[10],
            new("25"){Additional=UniversalPreservation.EditExtensions(converted.Attributes)});
        Assert.False(UniversalPreservation.HasRecord(edited));
        Assert.True(UniversalPreservation.HasRecord(converted));
        Fixture.Store.Publish(PathOf("extensions.dexarium"),collection,null);
        var read=Fixture.Store.Open(PathOf("extensions.dexarium")).Data!;
        Assert.Equal(245,read.Representations.Last().Attributes.Additional!["futureTrait"].GetProperty("opaque")[2].GetInt32());
    }
}
