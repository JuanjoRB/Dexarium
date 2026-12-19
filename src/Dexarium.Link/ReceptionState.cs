namespace Dexarium.Link;

public enum ReceptionState { Waiting, Pairing, Connected, Receiving, Received, Failed }

public sealed partial class Server
{
    volatile ReceptionState reception;
    public ReceptionState State=>!Active && pending==null && reception!=ReceptionState.Waiting?ReceptionState.Failed:reception;
    public string Notice=>!Active && pending==null?Status:status;
    void SetState(ReceptionState state,string message)
    {
        status=message;
        reception=state;
    }
    void Failed(string message)
    {
        // A lost receipt response must preserve an already verified delivery.
        if(pending==null)SetState(ReceptionState.Failed,message);
    }
}
