public class AdapterTests
{
    [Fact]
    public void Ambiguous()
    {
        var adapter = Fixture.Adapter;
        var a = adapter.Read(Fixture.Make());
        Assert.Equal("gb-rb",a.Format);
        adapter.CheckTitle(a,null);
        adapter.CheckTitle(a,"Red");
        adapter.CheckTitle(a,"Blue");
        Assert.Throws<InvalidDataException>(()=>adapter.CheckTitle(a,"Yellow"));
    }

    [Theory]
    [InlineData(0x2F2C,7)]
    [InlineData(0x30C2,0)]
    [InlineData(0x29C3,84)]
    [InlineData(0x284C,12)]
    [InlineData(0x2F34,84)]
    [InlineData(0x2CF0,60)]
    public void InvalidStructure(int offset,byte value)
    {
        var data = Fixture.Make();
        data[offset] = value;
        Fixture.Checksum(data);
        Assert.Throws<InvalidDataException>(()=>Fixture.Adapter.Read(data));
    }

    [Fact]
    public void BadChecksumAndLength()
    {
        var data = Fixture.Make();
        data[0x3523]++;
        Assert.Throws<InvalidDataException>(()=>Fixture.Adapter.Read(data));
        Assert.Throws<InvalidDataException>(()=>Fixture.Adapter.Read(data[..100]));
    }
}
