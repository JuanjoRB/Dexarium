using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Dexarium.Domain;
using Microsoft.AspNetCore.Http;

namespace Dexarium.Link;

public sealed partial class Server
{
    volatile LinkReturnCopy? outgoing;
    byte[]? returnRequest,returnReply,returnId,returnBaseline;
    bool returnExtended;
    public LinkReturnCopy? Outgoing=>outgoing;
    public bool ReturnStaged {get;private set;}

    public void QueueReturn(LinkReturnCopy copy)
    {
        if(Interlocked.CompareExchange(ref busy,1,0)!=0)throw new InvalidOperationException("Wait for the current request to finish.");
        try {
            if(!Native || !Active || pending!=null || delivery!=null || outgoing!=null)
                throw new InvalidOperationException("Start a new encrypted session for this return copy.");
            var verified=copy.Snapshot();
            var report=adapter.Read(verified.CopyBytes());adapter.CheckTitle(report,verified.Layout.Game);
            if(report.Format!=verified.Layout.Format)throw new InvalidDataException("Return title and format disagree.");
            outgoing=verified.WithTrainer(report.Trainer);
            SetState(Paired?ReceptionState.Connected:ReceptionState.Waiting,"Return copy ready · choose Receive on 3DS · SD staging only");
            Trace($"Return queued · title {verified.TitleId} · {verified.Layout.Size} bytes · live writes disabled");
        }finally {Volatile.Write(ref busy,0);}
    }

    async Task HandleReturn(HttpContext ctx)
    {
        var req=ctx.Request;var res=ctx.Response;bool done=req.Path=="/link/staged";bool extended=req.Path=="/link/receive";
        if(req.Method!="POST" || req.ContentLength!=(done?108:82)){res.StatusCode=400;return;}
        if(Interlocked.CompareExchange(ref busy,1,0)!=0){res.StatusCode=409;return;}
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,ctx.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        void Reject(int code,string reason){res.StatusCode=code;Trace($"Return HTTP {code} · {reason}");Failed("The copy could not be sent safely. Your source and console game are unchanged. Check the selected game and review Advanced details.");}
        try {
            if(!Active || challenge==null || console==null || !console.Equals(ctx.Connection.RemoteIpAddress))
            {Reject(403,"Pair again before receiving a copy");return;}
            if(outgoing is not {} copy){Reject(409,"Select a working save on Desktop first");return;}
            var frame=new byte[done?108:82];await req.Body.ReadExactlyAsync(frame,timeout.Token);
            var plain=new byte[frame.Length-28];
            using(var cipher=Cipher((byte)(done?7:5)))cipher.Decrypt(frame.AsSpan(0,12),frame.AsSpan(12,plain.Length),frame.AsSpan(^16),plain,challenge);
            byte[] response;
            if(done){
                if(returnId==null || !plain.AsSpan(0,16).SequenceEqual(returnId) ||
                   !plain.AsSpan(16,32).SequenceEqual(Convert.FromHexString(copy.WorkingHash)) ||
                   !plain.AsSpan(48,32).SequenceEqual((returnBaseline??[])))
                {Reject(409,"Staging or recovery fingerprint disagrees");return;}
                response=new byte[16];using var ack=Cipher(8);
                ack.Encrypt(frame.AsSpan(0,12),[],[],response,challenge);
                ReturnStaged=true;
                SetState(ReceptionState.Received,"Working copy and independent recovery backup verified on SD · live save unchanged");
                Trace($"SD staging confirmed · title {copy.TitleId} · working SHA-256 {copy.WorkingHash} · recovery SHA-256 {Convert.ToHexStringLower(returnBaseline!)}");
            }else{
                if(Encoding.ASCII.GetString(plain,0,16)!=copy.TitleId || plain[16]!=0 || plain[17]!=copy.Layout.Code ||
                    BinaryPrimitives.ReadInt32LittleEndian(plain.AsSpan(18))!=copy.Layout.Size)
                {Reject(409,"Wrong title, media, format or complete file size");return;}
                if(copy.OriginalKnown && !CryptographicOperations.FixedTimeEquals(plain.AsSpan(22,32),Convert.FromHexString(copy.BaselineHash)))
                {Reject(409,"The console save changed since import. Import it again before returning changes");return;}
                if(!copy.OriginalKnown && !extended){Reject(409,"Update Link to receive an existing save from another source");return;}
                var hash=SHA256.HashData(frame);
                if(returnRequest!=null){
                    if(returnExtended!=extended || !returnRequest.SequenceEqual(hash)){Reject(409,"A different return request already owns this session");return;}
                    response=returnReply!;
                }else{
                    var id=RandomNumberGenerator.GetBytes(16);var headerSize=extended?224:106;var payload=new byte[headerSize+copy.Layout.Size];
                    "DXR1"u8.CopyTo(payload);id.CopyTo(payload,4);Encoding.ASCII.GetBytes(copy.TitleId).CopyTo(payload,20);
                    payload[36]=0;payload[37]=copy.Layout.Code;BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(38),copy.Layout.Size);
                    plain.AsSpan(22,32).CopyTo(payload.AsSpan(42));Convert.FromHexString(copy.WorkingHash).CopyTo(payload,74);
                    if(extended){
                        BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(106),DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                        payload[114]=(byte)(copy.OriginalKnown?1:0);var trainer=Encoding.UTF8.GetBytes(copy.Trainer);
                        payload[115]=(byte)trainer.Length;trainer.CopyTo(payload,116);payload[180]=1;
                    }
                    copy.CopyBytes().CopyTo(payload,headerSize);response=new byte[payload.Length+28];RandomNumberGenerator.Fill(response.AsSpan(0,12));
                    using var cipher=Cipher(6);cipher.Encrypt(response.AsSpan(0,12),payload,response.AsSpan(12,payload.Length),response.AsSpan(^16),challenge);
                    returnId=id;returnReply=response;returnRequest=hash;returnBaseline=plain[22..54];returnExtended=extended;
                    SetState(ReceptionState.Receiving,"Sending working copy · waiting for SD backup and staging verification");
                    Trace($"Return sending · title {copy.TitleId} · {copy.Layout.Size} bytes");
                }
            }
            res.ContentLength=response.Length;await res.Body.WriteAsync(response,timeout.Token);
        }catch(AuthenticationTagMismatchException){Reject(403,"Return authentication failed");if(Interlocked.Increment(ref failures)>=5)lifetime.Cancel();}
        catch(Exception e) when(e is not OutOfMemoryException && !res.HasStarted){Reject(400,e is EndOfStreamException?"Incomplete return request":"Return interrupted or validation failed");}
        finally {Volatile.Write(ref busy,0);}
    }
}
