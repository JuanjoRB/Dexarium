using Dexarium.Presentation;
using PKHeX.Core;

public partial class UniversalTransferTests
{
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void WizardCommitsTheFreshlyReviewedRealServiceDraft(bool universal)
    {
        var source=Import(7,p=>{
            if(!universal)return;
            p.Species=64;p.CurrentLevel=40;p.HeldItem=234;
            p.Move1=(ushort)Move.Psyshock;p.Move2=(ushort)Move.DazzlingGleam;
        });
        var destination=Import(universal?1:7);var member=Deposit(source);
        var originals=library.Current!.AllSaves.ToDictionary(s=>s.Info.Id,s=>s.Bytes.ToArray());
        var before=File.ReadAllBytes(library.PathName!);
        TransferWizard? wizard=null;
        wizard=new(()=>library.PreviewTransfer(member,destination,1,universal:universal,universalDecisions:wizard!.Choices),
            (plan,consent)=>library.Transfer(plan,consent));
        wizard.Refresh();Assert.True(wizard.Next());Assert.Equal(TransferStep.Prepare,wizard.Step);
        if(universal){Assert.Equal(2,wizard.Unresolved);Assert.False(wizard.Next());wizard.SuggestMoves();}
        Assert.True(wizard.Next(),wizard.Preview?.Blocked);Assert.Equal(TransferStep.Review,wizard.Step);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!)); // All preparation is read-only.
        Assert.False(wizard.Consent);
        if(universal){Assert.False(wizard.Transfer());wizard.SetConsent(true);}
        Assert.True(wizard.Transfer(),wizard.DiagnosticError??wizard.Error);
        Assert.Equal("WorkingSave",library.Bank.Current(member).Kind);Assert.False(wizard.Transfer());
        foreach(var save in library.Current!.AllSaves)Assert.Equal(originals[save.Info.Id],save.Bytes);
        library.Open(library.PathName!,false);Assert.Equal("WorkingSave",library.Bank.Current(member).Kind);
    }
}
