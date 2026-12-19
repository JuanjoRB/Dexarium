using Dexarium.Engine;
public class EngineTests
{
    [Theory]
    [InlineData(false,"RED")]
    [InlineData(true,"BLUE")]
    public void Analyze(bool blue,string trainer)
    {
        var data = Fixture.Make(blue);
        var copy = data.ToArray();
        var a = new PkhexEngine().Analyze(data);
        Assert.Equal(copy,data);
        Assert.Equal(trainer,a.Trainer);
        Assert.Equal(258,a.TrainerId);
        Assert.StartsWith("7:",a.PlayTime);
        Assert.All(a.Pokemon,m=>Assert.Equal(5,m.Training.Length));
        Assert.Equal(1,a.Pokemon.Single(x=>x.Box==0).Species);
        Assert.Equal("TAIL",a.Pokemon.Single(x=>x.Box==1).Nickname);
        if (blue) Assert.Equal(25,a.Pokemon.Single(x=>x.Box==7).Species);
        Assert.Equal(2,a.Dex.Count(x=>x.Seen));
        Assert.Single(a.Dex,x=>x.Owned);
        Assert.Contains(2,a.SetFlags);
    }
}
