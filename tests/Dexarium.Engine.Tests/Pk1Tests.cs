using Dexarium.Engine;

public class Pk1Tests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InternationalSingleListRoundTrip(bool party)
    {
        var raw=Fixture.Make();
        int offset=party?0x2F2C:0x30C0, capacity=party?6:20, stride=party?44:33;
        int start=offset+2+capacity, names=start+capacity*stride;
        byte[] components=[raw[offset+1],..raw.AsSpan(start,stride),..raw.AsSpan(names,11),..raw.AsSpan(names+11*capacity,11)];
        var codec=new PkhexEngine();
        var file=codec.FramePk1(party?"gb-rb-int-party-v1":"gb-rb-int-box-v1",components);
        Assert.Equal(69,file.Length);
        Assert.Equal(party?"BUD":"TAIL",codec.InspectPk1(file).Nickname);
        Assert.Equal(components[1..(stride+1)],file[3..(stride+3)]);
        Assert.Equal(components[^22..],file[^22..]);
        Assert.Equal(file,codec.FramePk1("pk1-int",file));
        file[2]=0;
        Assert.Throws<InvalidDataException>(()=>codec.InspectPk1(file));
        Assert.Throws<InvalidDataException>(()=>codec.InspectPk1(new byte[59]));
    }
}
