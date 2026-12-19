using System.Text.Json;
using System.Text;
using Dexarium.Domain;

public partial class UniversalPreservationTests
{
    [Theory]
    [InlineData("valid")] [InlineData("schema")] [InlineData("state")] [InlineData("token")]
    [InlineData("duplicate")] [InlineData("foreign")] [InlineData("context")]
    public void ItemCustodyIsVersionedAndBoundToAncestry(string variation)
    {
        var (collection,original,derived)=Make();var graph=collection.Data!;
        var token=Digest.Hash(Encoding.UTF8.GetBytes($"item/1/{original.PokemonId}/{original.Id}/{original.Sha256}/3/13"));
        var item=new UniversalItemCustody(1,token,original.Id,13,3,"Potion","MetadataOnly");
        item=variation switch {
            "schema"=>item with {Schema=2},"state"=>item with {State="RestoredAgain"},
            "token"=>item with {Token=new string('A',64)},"foreign"=>item with {AcquiredRepresentation=Guid.NewGuid()},
            "context"=>item with {State="Attached",AttachedValue=13,AttachedGeneration=3},_=>item};
        var record=UniversalPreservation.Read(derived)!;
        var to=record.To with {Additional=new(){[UniversalItems.Key]=JsonSerializer.SerializeToElement(variation=="duplicate"?new[]{item,item}:new[]{item})}};
        SetRecord(graph,derived,record with {To=to},reseal:true);
        if(variation=="valid")graph.Validate([]);
        else Assert.Throws<InvalidDataException>(()=>graph.Validate([]));
    }
}
