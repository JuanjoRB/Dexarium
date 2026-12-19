using System.Text.Json;
using Dexarium.Application;

namespace Dexarium.Presentation;

public enum TransferStep { Destination, Prepare, Review }

// Owns presentation state only. Every draft and write still comes from Library.
public sealed class TransferWizard(Func<TransferPreview> validate,Action<TransferPreview,bool> commit)
{
    readonly Dictionary<string,string> choices=new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string,string> Choices=>choices;
    public TransferStep Step {get;private set;}
    public TransferPreview? Preview {get;private set;}
    public bool Consent {get;private set;}
    public bool Cancelled {get;private set;}
    public bool Completed {get;private set;}
    public string? Error {get;private set;}
    public string? DiagnosticError {get;private set;}
    public int Unresolved=>Preview is {} p?TransferWizardText.Unresolved(p,choices):0;
    public bool Ready=>Preview is {} p && p.Compatible && (p.Plan?.Ready??true) && Unresolved==0;
    public bool CanNext=>!Cancelled && !Completed && Preview!=null && (Step switch {
        TransferStep.Destination=>Preview.Target.Capacity>0 && Preview.Target.Free>0,
        TransferStep.Prepare=>Ready,_=>false});
    public bool CanTransfer=>!Cancelled && !Completed && Step==TransferStep.Review && Ready &&
        UniversalText.CanConfirm(Preview!,Consent);

    public void Refresh()
    {
        if(Cancelled || Completed)return;
        Consent=false;Error=null;DiagnosticError=null;
        try{Preview=validate();}
        catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException or ArgumentException or IOException){
            Preview=null;Error="The destination could not be checked. Review your selections.";DiagnosticError=ex.Message;
        }
    }
    public void DestinationChanged(){choices.Clear();Step=TransferStep.Destination;Refresh();}
    public void Choose(string key,string? value)
    {
        if(Cancelled || Completed)return;
        if(key.StartsWith("Move",StringComparison.Ordinal) || key=="EXP")
            foreach(var move in choices.Keys.Where(k=>k.StartsWith("move.",StringComparison.Ordinal)).ToArray())choices.Remove(move);
        if(value==null)choices.Remove(key);else choices[key]=value;
        Step=TransferStep.Prepare;Refresh();
    }
    public void SuggestMoves()
    {
        if(Preview==null || Cancelled || Completed)return;
        foreach(var choice in UniversalText.SuggestMoves(Preview.Moves,choices))choices[choice.Key]=choice.Value;
        Step=TransferStep.Prepare;Refresh();
    }
    public bool Next()
    {
        Refresh();
        if(!CanNext)return false;
        Step++;return true;
    }
    public void Back()
    {
        if(Step==TransferStep.Destination || Cancelled || Completed)return;
        Step--;Refresh();
    }
    public void SetConsent(bool value)=>Consent=value && Step==TransferStep.Review && Ready && !Cancelled && !Completed;
    public void Cancel(){if(Completed)return;Cancelled=true;Consent=false;Preview=null;}

    static string ReviewKey(TransferPreview p)=>JsonSerializer.Serialize(new {
        p.Member,p.Save,p.Generation,p.Target,p.Return,p.Blocked,p.Warning,p.Revision,p.Universal,
        Digest=p.Universal?p.Digest:null,p.Changes,p.Moves,p.Decisions,p.Plan});
    public bool Transfer()
    {
        if(!CanTransfer)return false;
        var reviewed=Preview!;bool consent=Consent;
        Refresh(); // Never commit a draft that has not just been validated.
        if(!Ready){Step=TransferStep.Prepare;Error="The destination needs attention. Review the choices again.";return false;}
        if(ReviewKey(reviewed)!=ReviewKey(Preview!)){
            Error="The transfer details changed. Review them again before confirming.";return false;
        }
        Consent=consent;
        try{commit(Preview!,Preview!.Universal && Consent);Completed=true;Consent=false;return true;}
        catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException or ArgumentException or IOException){
            Consent=false;Error="The transfer could not be completed. Check the details before trying again.";DiagnosticError=ex.Message;return false;
        }
    }
}
