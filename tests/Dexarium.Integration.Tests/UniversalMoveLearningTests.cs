using Dexarium.Domain;
using Dexarium.Engine;
using PKHeX.Core;
using Dexarium.Presentation;
using Dexarium.Application;

public class UniversalMoveLearningTests
{
    static UniversalMoveReview[] Review(PKM p,GameVersion game,int maximum,ushort[] moves,Dictionary<string,string>? choices=null)=>
        UniversalMoveLearning.Review(p,game,maximum,moves,[10,9,8,7],[0,1,2,3],choices,EntityContext.Gen7);

    [Fact]
    public void KadabraHasNamedConflictsAndVerifiedRankedPsychicReplacements()
    {
        var p=new PK1 {Species=64,CurrentLevel=40};
        var report=Review(p,GameVersion.RD,165,[(ushort)Move.Psyshock,(ushort)Move.DazzlingGleam,(ushort)Move.Psychic,(ushort)Move.Thunderbolt]);
        Assert.Equal([UniversalMoveState.Absent,UniversalMoveState.Absent,UniversalMoveState.Compatible,UniversalMoveState.NotLearnable],report.Select(r=>r.State));
        Assert.Equal("Psyshock",report[0].Name);
        Assert.Contains(report[0].Candidates,c=>c.Id==(ushort)Move.Psybeam);
        Assert.Equal("Confusion",report[0].Candidates[0].Name); // Psychic is already retained; ordinary psychic attacks rank first.
        Assert.DoesNotContain(report[0].Candidates,c=>c.Id==(ushort)Move.Thunderbolt);
        Assert.True(report[2].Resolved);
        Assert.Equal(8,report[2].PP);
    }

    [Fact]
    public void ChoicesRecalculateAndRejectStaleOrDuplicateSelections()
    {
        var p=new PK1 {Species=64,CurrentLevel=40};
        ushort[] moves=[(ushort)Move.Psyshock,(ushort)Move.DazzlingGleam,(ushort)Move.Psychic,0];
        var choices=new Dictionary<string,string>{{"move.1",((ushort)Move.Psybeam).ToString()},{"move.2",((ushort)Move.Recover).ToString()}};
        Assert.All(Review(p,GameVersion.RD,165,moves,choices),r=>Assert.True(r.Resolved));
        choices["move.2"]=choices["move.1"];
        Assert.Contains(Review(p,GameVersion.RD,165,moves,choices),r=>!r.Resolved);
        choices["move.1"]=((ushort)Move.Thunderbolt).ToString();
        Assert.False(Review(p,GameVersion.RD,165,moves,choices)[0].Resolved);
        Assert.False(Review(p,GameVersion.RD,165,moves)[0].Resolved); // Cancellation has no implicit choices.
    }

    [Fact]
    public void NoCandidatesDoesNotInventOrSilentlyEraseMoves()
    {
        var report=Review(new PK1{Species=129,CurrentLevel=5},GameVersion.RD,165,[(ushort)Move.Psyshock,(ushort)Move.Splash,0,0]);
        Assert.Empty(report[0].Candidates);
        Assert.False(report[0].Resolved);
        Assert.Equal("Psyshock",report[0].Name);
        var empty=Review(new PK1{Species=129,CurrentLevel=5},GameVersion.RD,165,[(ushort)Move.Splash,0,0,0],new(){{"move.1","0"}});
        Assert.False(empty[0].Resolved);
    }

    [Fact]
    public void EventMoveIsNotAnOrdinarySuggestionOrAutomaticApproval()
    {
        var report=Review(new PK7{Species=25,CurrentLevel=50,Version=GameVersion.UM,Language=2},GameVersion.UM,728,[(ushort)Move.Fly,(ushort)Move.ThunderWave,0,0]);
        Assert.Equal(UniversalMoveState.HistoryRequired,report[0].State);
        Assert.False(report[0].Resolved);
        Assert.DoesNotContain(report[0].Candidates,c=>c.Id==(ushort)Move.Fly);
        var choices=new Dictionary<string,string>{{"move.1","history"}};
        Assert.True(Review(new PK7{Species=25,CurrentLevel=50,Version=GameVersion.UM,Language=2},GameVersion.UM,728,[(ushort)Move.Fly,0,0,0],choices)[0].Resolved);
    }

    [Fact]
    public void EarlierEvolutionIsHistoryNotOrdinaryCurrentStageLearning()
    {
        var report=Review(new PK7{Species=26,CurrentLevel=50,Version=GameVersion.UM,Language=2},GameVersion.UM,728,[(ushort)Move.Agility,0,0,0]);
        Assert.Equal(UniversalMoveState.HistoryRequired,report[0].State);
        Assert.DoesNotContain(report[0].Candidates,c=>c.Id==(ushort)Move.Agility);
    }

    [Theory]
    [InlineData(GameVersion.RD,false)]
    [InlineData(GameVersion.YW,true)]
    public void ExactGameAndLevelAreUsed(GameVersion game,bool available)
    {
        var report=Review(new PK1{Species=64,CurrentLevel=20},game,165,[(ushort)Move.Kinesis,0,0,0]);
        Assert.Equal(available,report[0].State==UniversalMoveState.Compatible);
        Assert.DoesNotContain(report[0].Candidates,c=>c.Id==(ushort)Move.Recover); // Learned later.
    }

    [Fact]
    public void SuggestionsAreUniqueExplicitAndCannotEnableUnresolvedConfirmation()
    {
        var report=Review(new PK1{Species=64,CurrentLevel=40},GameVersion.RD,165,[(ushort)Move.Psyshock,(ushort)Move.DazzlingGleam,(ushort)Move.Psychic,0]);
        var choices=UniversalText.SuggestMoves(report,new Dictionary<string,string>{{"Nickname","current"}});
        Assert.Equal("current",choices["Nickname"]);
        Assert.NotEqual(choices["move.1"],choices["move.2"]);
        Assert.DoesNotContain(choices.Values,v=>v is "history" or "0");
        Assert.All(Review(new PK1{Species=64,CurrentLevel=40},GameVersion.RD,165,[(ushort)Move.Psyshock,(ushort)Move.DazzlingGleam,(ushort)Move.Psychic,0],choices),m=>Assert.True(m.Resolved));
        var plan=new TransferPreview(Guid.NewGuid(),Guid.NewGuid(),1,new StorageTarget(1,0,20),false,null,"","",""){Universal=true,Moves=report};
        Assert.False(UniversalText.CanConfirm(plan,true));
        Assert.Equal("Psyshock → Choose below",UniversalText.MoveSummary(report[0]));
    }

    [Theory]
    [InlineData(GameVersion.D)] [InlineData(GameVersion.P)] [InlineData(GameVersion.Pt)]
    public void IncompletePinnedTutorDataDoesNotCrashOrInventCandidates(GameVersion game)
    {
        var report=Review(new PK4{Species=25,CurrentLevel=40,Version=game},game,467,[(ushort)Move.ThunderPunch,(ushort)Move.ThunderWave,0,0]);
        Assert.Equal(UniversalMoveState.HistoryRequired,report[0].State);
        Assert.Contains("tutor data",report[0].Reason);
        Assert.DoesNotContain(report[0].Candidates,c=>c.Id==(ushort)Move.ThunderPunch);
        Assert.Contains(report[0].Candidates,c=>c.Id==(ushort)Move.Thunderbolt);
        Assert.True(report[1].Resolved);
    }

    [Theory]
    [InlineData((byte)1,false)] [InlineData((byte)2,true)]
    public void RotomReplacementsRespectTheExactForm(byte form,bool hydro)
    {
        var report=Review(new PK7{Species=479,Form=form,CurrentLevel=40,Version=GameVersion.UM},GameVersion.UM,728,[(ushort)Move.DazzlingGleam,0,0,0]);
        Assert.Equal(hydro,report[0].Candidates.Any(c=>c.Id==(ushort)Move.HydroPump));
        if(hydro)Assert.Equal("Form-specific move",report[0].Candidates.Single(c=>c.Id==(ushort)Move.HydroPump).Method);
    }
}
