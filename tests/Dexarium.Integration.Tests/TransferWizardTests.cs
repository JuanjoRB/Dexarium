using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Presentation;

public class TransferWizardTests
{
    static TransferPreview Plan(bool universal=true)=>new(Guid.Empty,Guid.Empty,1,new(1,0,20,1),false,null,"Reviewed warning","revision","digest"){
        Universal=universal,Plan=universal?new([],[],[],null):null};
    static TransferWizard Review(Func<TransferPreview> validate,Action<TransferPreview,bool>? write=null)
    {
        var wizard=new TransferWizard(validate,write??((_,_)=>{}));wizard.Refresh();
        Assert.Equal(TransferStep.Destination,wizard.Step);Assert.True(wizard.Next());
        Assert.Equal(TransferStep.Prepare,wizard.Step);Assert.True(wizard.Next());
        Assert.Equal(TransferStep.Review,wizard.Step);return wizard;
    }
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void ThreeStepsRevalidateAndGateConfirmationWithoutChangingAuthenticRules(bool universal)
    {
        int reads=0,writes=0;bool accepted=false;
        var wizard=Review(()=>{reads++;return Plan(universal);},(_,consent)=>{writes++;accepted=consent;});
        Assert.Equal(3,reads);Assert.False(wizard.Consent);Assert.Equal(!universal,wizard.CanTransfer);
        if(universal){Assert.False(wizard.Transfer());wizard.SetConsent(true);}
        Assert.True(wizard.Transfer());Assert.Equal(4,reads);Assert.Equal(1,writes);Assert.Equal(universal,accepted);
        Assert.True(wizard.Completed);Assert.False(wizard.Transfer());Assert.Equal(1,writes);
    }
    [Fact]
    public void BackAndDestinationChangesClearConsentAndNeverWrite()
    {
        var wizard=Review(()=>Plan(),(_,_)=>Assert.Fail("Navigation must not write"));
        wizard.SetConsent(true);wizard.Back();Assert.Equal(TransferStep.Prepare,wizard.Step);Assert.False(wizard.Consent);
        Assert.True(wizard.Next());Assert.False(wizard.Consent);wizard.SetConsent(true);
        wizard.DestinationChanged();Assert.Equal(TransferStep.Destination,wizard.Step);Assert.False(wizard.Consent);Assert.Empty(wizard.Choices);
    }
    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void CancelAtAnyStepNeverCommits(int step)
    {
        var wizard=new TransferWizard(()=>Plan(),(_,_)=>Assert.Fail("Cancel must not write"));wizard.Refresh();
        for(int i=0;i<step;i++)Assert.True(wizard.Next());
        wizard.Cancel();Assert.True(wizard.Cancelled);Assert.False(wizard.Next());Assert.False(wizard.Transfer());Assert.Null(wizard.Preview);
    }
    static UniversalMoveReview Conflict(int slot,string name)=>new(slot,473,name,10,0,UniversalMoveState.Absent,"Verified engine reason",
        [new(60,"Psybeam","Psychic","Level-up","Verified learning data",1),new(105,"Recover","Normal","Level-up","Verified learning data",0)],null,null,false);
    [Fact]
    public void MultipleConflictsAreCountedOnceAndSuggestionsRequireAnExplicitAction()
    {
        TransferWizard? wizard=null;
        TransferPreview Validate(){
            var moves=new[]{Conflict(1,"Psyshock"),Conflict(2,"Dazzling Gleam")}.Select(m=>m with {
                Resolved=wizard!.Choices.ContainsKey(m.Key),Choice=wizard.Choices.GetValueOrDefault(m.Key),Result="chosen"}).ToArray();
            var issues=moves.Select(m=>new CompatibilityIssue(m.Key,m.Name,CompatibilityKind.Choice,m.Reason,m.Resolved)).ToArray();
            return Plan() with {Blocked=moves.All(m=>m.Resolved)?null:"Choose moves",Moves=moves,Plan=new(issues,moves,[],null)};
        }
        wizard=new(Validate,(_,_)=>{});wizard.Refresh();Assert.True(wizard.Next());Assert.Equal(2,wizard.Unresolved);
        Assert.False(wizard.Next());Assert.Empty(wizard.Choices);
        wizard.SuggestMoves();Assert.Equal(0,wizard.Unresolved);Assert.Equal(2,wizard.Choices.Count);
        Assert.NotEqual(wizard.Choices["move.1"],wizard.Choices["move.2"]);Assert.True(wizard.Next());Assert.False(wizard.Consent);
    }
    [Fact]
    public void ImpossibleAndFailedValidationCannotReachConfirmation()
    {
        var blocked=Plan() with {Blocked="Unavailable",Plan=new([new("species","Species",CompatibilityKind.Impossible,"Actual reason")],[],[],null)};
        var wizard=new TransferWizard(()=>blocked,(_,_)=>Assert.Fail("Invalid must not write"));wizard.Refresh();Assert.True(wizard.Next());
        Assert.Equal(0,wizard.Unresolved);Assert.False(wizard.Next());Assert.False(wizard.CanTransfer);
        var failed=new TransferWizard(()=>throw new InvalidDataException("Full diagnostic"),(_,_)=>{});failed.Refresh();
        Assert.False(failed.Next());Assert.Equal("Full diagnostic",failed.DiagnosticError);
    }
    [Fact]
    public void ChangedOrFailedFinalValidationRequiresAnotherReview()
    {
        var plan=Plan();int writes=0;var wizard=Review(()=>plan,(_,_)=>writes++);wizard.SetConsent(true);
        plan=plan with {Digest="different"};Assert.False(wizard.Transfer());Assert.Equal(0,writes);Assert.False(wizard.Consent);
        wizard.SetConsent(true);plan=plan with {Blocked="Destination full"};Assert.False(wizard.Transfer());
        Assert.Equal(TransferStep.Prepare,wizard.Step);Assert.Equal(0,writes);
    }
    [Fact]
    public void FailedCommitClearsConsentAndKeepsDiagnostics()
    {
        var wizard=Review(()=>Plan(),(_,_)=>throw new IOException("Archive publication failed"));wizard.SetConsent(true);
        Assert.False(wizard.Transfer());Assert.False(wizard.Consent);Assert.False(wizard.Completed);
        Assert.Equal("Archive publication failed",wizard.DiagnosticError);
    }
    [Fact]
    public void RestorationChoicesAndLaterChangesCannotKeepOldConsent()
    {
        var question=new UniversalDecision("Nickname",UniversalValue.Of("OLD"),UniversalValue.Of("NEW"));
        TransferWizard? wizard=null;
        TransferPreview Validate()=>Plan() with {Blocked=wizard!.Choices.ContainsKey("Nickname")?null:"Choose version",Decisions=[question]};
        wizard=new(Validate,(_,_)=>{});wizard.Refresh();Assert.True(wizard.Next());Assert.Equal(1,wizard.Unresolved);
        wizard.Choose("Nickname","earlier");Assert.True(wizard.Next());wizard.SetConsent(true);
        wizard.Choose("Nickname","current");Assert.False(wizard.Consent);Assert.Equal(TransferStep.Prepare,wizard.Step);
        Assert.Equal("Natural stats",TransferWizardText.Field("IV_ATK"));Assert.Equal("Extra move uses",TransferWizardText.Field("Move1_PPUps"));
        Assert.Contains("if you edit",TransferWizardText.Preservation);
    }
    [Fact]
    public void ReviewUsesActualFinalSlotsIncludingRemovalAndRestoration()
    {
        var plan=Plan() with {Changes=[new("Move1",UniversalValue.Of(473),UniversalValue.Of(0),"UserSelected","Explicit earlier value")]};
        Assert.Equal(["Psyshock → No move"],TransferWizardText.ReviewMoves(plan,["473","0","0","0"],_=>"Psyshock"));
        var longText=string.Concat(Enumerable.Repeat("Pokémon très long 日本語 español ",100));
        var item=new UniversalItemCustody(1,new string('A',64),Guid.NewGuid(),234,7,longText,"MetadataOnly");
        Assert.Contains(longText,TransferWizardText.ItemSummary(new([item],0,"No item","",new(false,""))));
        Assert.DoesNotContain("immutable",TransferWizardText.Preservation);Assert.DoesNotContain("synthetic",TransferWizardText.Consent);
    }
}
