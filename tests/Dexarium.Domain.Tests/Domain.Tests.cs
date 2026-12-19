using Dexarium.Domain;
using Dexarium.Completion;
using System.Text.Json;

public class DomainTests
{
    [Fact]
    public void FutureGenerationHasNoImpliedCapabilities()
    {
        var next = new Registry([42],[new("Future",42,"new","future",true,false,false,"future",false,false,false,"unknown")],[]);
        using var data = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(next));
        var game = Registry.Load(data).Games.Single();
        Assert.True(game.Recognized);
        Assert.False(game.Readable || game.Writable || game.EntityReadable || game.Trading || game.OfficialMigration);
    }

    [Fact]
    public void OnlyMeasuredObjectives()
    {
        var lines = new Kanto().Report(Fixture.Adapter.Read(Fixture.Make()));
        Assert.Contains("2/8",lines[0]);
        Assert.Contains("unverified",lines[3]);
        Assert.Contains("Unverified",lines[4]);
    }
}
