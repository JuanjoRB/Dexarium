using Dexarium.Presentation;
using Dexarium.Domain;
using Dexarium.Engine;
using PKHeX.Core;

public class LegalityTests
{
    static byte[] Bulbasaur(byte level,ushort move)
    {
        var p=new PK1(false){Species=1,Nickname="BULBASAUR",OriginalTrainerName="RED",TID16=12345,
            CurrentLevel=level,Move1=move,Move2=45,DV16=0xAB98};
        p.ResetPartyStats();
        return PokeList1.WrapSingle(p).ToArray();
    }

    [Fact]
    public void RealChecksPrioritizeInvalidMovesAndRefreshOnByteChanges()
    {
        var engine=new PkhexEngine();
        var bytes=Bulbasaur(5,33);
        var before=bytes.ToArray();
        var legal=engine.CheckLegality("pk1-int",bytes);
        Assert.Equal(LegalityStatus.Legal,legal.Status);
        Assert.Empty(legal.Issues);
        Assert.Equal(before,bytes);
        Assert.Equal(LegalityStatus.Unavailable,engine.CheckLegality("future",bytes).Status);
        Bulbasaur(50,33).CopyTo(bytes,0);
        Assert.Equal(LegalityStatus.Fishy,engine.CheckLegality("pk1-int",bytes).Status);
        Bulbasaur(50,165).CopyTo(bytes,0);
        var result=engine.CheckLegality("pk1-int",bytes);
        Assert.Equal(LegalityStatus.Illegal,result.Status);
        Assert.Contains("Move 1",result.FirstIssue);
        Assert.Contains(result.Issues,x=>x.Status==LegalityStatus.Fishy);
    }

    [Fact]
    public void AdvisoryExplainsExactXpAndNeverMasksAnInvalidMove()
    {
        var engine=new PkhexEngine();
        var valid=engine.CheckLegality("pk1-int",Bulbasaur(5,33));
        Assert.Equal("Valid",valid.Status.Label());
        var note=engine.CheckLegality("pk1-int",Bulbasaur(50,33));
        Assert.Equal("Valid*",note.Status.Label());
        Assert.Contains("level 50",note.Summary());
        Assert.Contains("Rare Candy",note.Summary());
        Assert.DoesNotContain("Fishy",note.Summary());
        var invalid=engine.CheckLegality("pk1-int",Bulbasaur(50,165));
        Assert.Equal("Illegal",invalid.Status.Label());
        Assert.Contains("Move 1",invalid.Summary());
        Assert.Equal("Unavailable",engine.CheckLegality("unknown",[]).Status.Label());
        Assert.Equal("Valid* → Valid · Moves",LegalityText.HistoryLabel("Fishy → Legal · Moves"));
    }

    [Fact]
    public void CapturedPartyAndPcUseTheirOwnLayouts()
    {
        var full=Bulbasaur(5,33);
        var engine=new PkhexEngine();
        byte[] party=[full[1],..full[3..]];
        byte[] box=[full[1],..full[3..36],..full[47..]];
        Assert.Equal(LegalityStatus.Legal,engine.CheckLegality("gb-rb-int-party-v1",party).Status);
        Assert.Equal(LegalityStatus.Legal,engine.CheckLegality("gb-rb-int-box-v1",box).Status);
        Assert.Equal(LegalityStatus.Unavailable,engine.CheckLegality("gb2-int-box",box).Status);
    }

    [Theory]
    [InlineData("pk1-int",69)]
    [InlineData("gb-rb-int-party-v1",1)]
    [InlineData("gb2-int-box",55)]
    [InlineData("gb2-int-party",0)]
    public void MalformedIsUnavailable(string format,int length)
    {
        var result=new PkhexEngine().CheckLegality(format,new byte[length]);
        Assert.Equal(LegalityStatus.Unavailable,result.Status);
        Assert.NotEmpty(result.FirstIssue);
    }
}
