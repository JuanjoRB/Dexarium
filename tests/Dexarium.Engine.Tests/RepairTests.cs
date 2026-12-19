using Dexarium.Domain;
using Dexarium.Engine;
using PKHeX.Core;

public class RepairTests
{
    readonly PkhexEngine engine=new();
    static byte[] Starter(ushort move=165,byte level=5)
    {
        var p=new PK1(false){Species=1,Nickname="BULBASAUR",OriginalTrainerName="RED",TID16=12345,
            CurrentLevel=level,Move1=move,Move2=45,DV16=0xAB98};
        p.ResetPartyStats();
        return PokeList1.WrapSingle(p);
    }
    [Theory]
    [InlineData(Repair.Moves)]
    [InlineData(Repair.Preserve)]
    public void CloneOnly(Repair op)
    {
        var bytes=Starter();
        var preview=engine.PreviewRepair("pk1-int",bytes,op);
        Assert.Equal(Starter(),bytes);
        Assert.Equal(RepairOutcome.Success,preview.Outcome);
        Assert.Contains(preview.Changes,c=>c.Field=="Move 1" && c.After=="Tackle");
        Assert.Equal(LegalityStatus.Legal,preview.After.Status);
        Assert.Equal("RED",preview.Attributes!.Trainer);
    }

    [Fact]
    public void CrystalMet()
    {
        var p=new PK2(false){Species=152,Nickname="CHIKORITA",OriginalTrainerName="JO",TID16=321,
            CurrentLevel=10,Move1=33,MetLocation=120,MetLevel=60,MetTimeOfDay=1};
        var list=PokeList2.WrapSingle(p);
        byte[] box=[list[1],..list.AsSpan(3,32),..list.AsSpan(list.Length-22)];
        var result=engine.PreviewRepair("gb2-int-box",box,Repair.Met);
        Assert.Contains(result.Changes,c=>c.Field=="Met level" && c.After=="5");
        Assert.Contains(result.Changes,c=>c.Field=="Met location");
        Assert.Equal(55,result.Bytes!.Length);
        Assert.Equal(60,p.MetLevel);
    }

    [Fact]
    public void OutcomesAndUnsupported()
    {
        Assert.Equal(RepairOutcome.NoChanges,engine.PreviewRepair("pk1-int",Starter(33),Repair.Preserve).Outcome);
        Assert.Equal(RepairOutcome.Failure,engine.PreviewRepair("pk1-int",Starter(),Repair.Met).Outcome);
        Assert.Equal(RepairOutcome.Failure,engine.PreviewRepair("future",Starter(),Repair.Moves).Outcome);
        Assert.Equal(RepairOutcome.Failure,engine.PreviewRepair("pk1-int",[1],Repair.Moves).Outcome);
        Assert.Equal(RepairOutcome.Partial,engine.PreviewRepair("pk1-int",Starter(165,50),Repair.Moves).Outcome);
    }
}
