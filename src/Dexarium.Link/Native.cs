using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Dexarium.Domain;
using Microsoft.AspNetCore.Http;

namespace Dexarium.Link;

public sealed partial class Server
{
    public string PairCode {get;private set;}="";
    public bool Native=>PairCode.Length!=0;
    byte[]? challenge, delivery, receipt;
    IPAddress? console;
    Task beacons=Task.CompletedTask;

    void EnableNative()
    {
        if(!ChaCha20Poly1305.IsSupported)throw new PlatformNotSupportedException("Encrypted Link requires ChaCha20-Poly1305.");
        PairCode=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        status="Waiting for a 3DS";
    }

    async Task RespondToDiscovery()
    {
        try
        {
            using var listener=new UdpClient(new IPEndPoint(IPAddress.Any,35817));
            using var sender=new UdpClient(new IPEndPoint(local,0));
            var response=Encoding.ASCII.GetBytes($"DX3/1 {Port}");
            while(Active && pending==null)
            {
                var request=await listener.ReceiveAsync(lifetime.Token);
                if(request.Buffer.AsSpan().SequenceEqual("DX3/1 DISCOVER"u8) &&
                   Allowed(request.RemoteEndPoint.Address) && Active && pending==null)
                    await sender.SendAsync(response,request.RemoteEndPoint,lifetime.Token);
            }
        }
        catch(OperationCanceledException){}
        catch(SocketException){ /* Periodic announcements still support discovery. */ }
    }

    Task Discover()=>Task.WhenAll(Announce(),RespondToDiscovery());

    async Task Announce()
    {
        try
        {
            var mask=Interfaces().First(a=>a.Address.Equals(local)).IPv4Mask;
            var broadcast=new IPAddress(local.GetAddressBytes().Zip(mask.GetAddressBytes(),(x,m)=>(byte)(x|~m)).ToArray());
            using var udp=new UdpClient(new IPEndPoint(local,0)){EnableBroadcast=true};
            byte[] packet=Encoding.ASCII.GetBytes($"DX3/1 {Port}");
            while(Active && pending==null)
            {
                await udp.SendAsync(packet,new IPEndPoint(broadcast,35816),lifetime.Token);
                await Task.Delay(1000,lifetime.Token);
            }
        }
        catch(OperationCanceledException){}
        catch(Exception e) when(e is SocketException or InvalidOperationException)
        { if(console==null)status="Discovery unavailable · enter IP and port manually"; }
    }

    ChaCha20Poly1305 Cipher(byte role,byte[]? selected=null)=>new(SHA256.HashData([role,..(selected??acceptedKey??Convert.FromHexString(PairCode))]));

    async Task HandleNative(HttpContext ctx)
    {
        if(ctx.Request.Path is var route && (route=="/link/return" || route=="/link/staged" || route=="/link/receive")){await HandleReturn(ctx);return;}
        var req=ctx.Request;
        var res=ctx.Response;
        bool manual=req.Path=="/link/confirm";
        bool begin=req.Path=="/link/manual";
        bool pair=manual || req.Path=="/link/pair";
        bool ownsRequest=false;
        string stage=begin?"Manual pairing":pair?"Pairing proof":"Save upload";
        void Reject(int code,string reason){
            Trace($"{stage} · HTTP {code} · {reason}");
            if(ownsRequest || Volatile.Read(ref busy)==0)Failed(code==403?"The connection could not be verified. Your game is unchanged. Start a fresh pairing session.":"The copy could not be received safely. Your game is unchanged. Keep the original and review Advanced details before retrying.");
            res.StatusCode=code;
        }
        if(req.Method!="POST" || (!begin && !pair && req.Path!="/link/save")){Reject(404,"Unknown route");return;}
        if(req.ContentLength is not long n || (begin?n!=256:pair?n!=28:n<32768+45 || n>Math.Min(limit,524288)+45))
        {Reject(413,$"Invalid declared size {req.ContentLength} · configured limit {limit}");return;}
        if(Interlocked.CompareExchange(ref busy,1,0)!=0){Reject(409,"Session busy or conflicting request");return;}
        ownsRequest=true;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,ctx.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            var peer=ctx.Connection.RemoteIpAddress!;
            if(console!=null && !peer.Equals(console)){Reject(403,"Pairing or session unavailable");return;}
            if(pending==null)SetState(begin || pair?ReceptionState.Pairing:ReceptionState.Receiving,
                begin || pair?"Pairing with 3DS…":"Receiving encrypted save…");
            var frame=new byte[n];
            int received=0;
            Trace($"{stage} · expecting {n} bytes");
            while(received<n){
                stage=$"Receiving frame ({received}/{n} bytes)";
                int read=await req.Body.ReadAsync(frame.AsMemory(received),timeout.Token);
                if(read==0)throw new EndOfStreamException();
                received+=read;
            }
            stage=begin || pair?"Pairing":"Authenticating save";
            byte[] response;
            if(begin)
            {
                if(Paired || ++offers>5){Reject(409,"Session busy or conflicting request");return;}
                response=BeginManual(peer,frame);
            }
            else if(pair)
            {
                var nonce=frame[..12];
                byte[]? selected=acceptedKey;
                if(manual && !Paired)
                {
                    if(manualOffer is not {} offer || offer.Minute!=Minute || !peer.Equals(offer.Peer)){Reject(403,"Pairing or session unavailable");return;}
                    selected=offer.Key;
                }
                using var verify=Cipher(1,selected);
                verify.Decrypt(nonce.AsSpan(),[],frame[12..],[]);
                if(challenge!=null && !challenge.SequenceEqual(nonce)){Reject(409,"Session busy or conflicting request");return;}
                acceptedKey=selected;
                console=peer;
                challenge=nonce;
                response=new byte[16];
                using var proof=Cipher(2);
                proof.Encrypt(nonce.AsSpan(),[],[],response);
                if(pending==null)SetState(ReceptionState.Connected,"Connected · select a game on your 3DS");
            }
            else
            {
                if(outgoing!=null){Reject(409,"This session is reserved for returning a working copy");return;}
                if(challenge==null){Reject(403,"Pairing or session unavailable");return;}
                var hash=SHA256.HashData(frame);
                if(delivery!=null)
                {
                    if(!delivery.SequenceEqual(hash)){Reject(409,"Session busy or conflicting request");return;}
                    response=receipt!;
                }
                else
                {
                    byte[] plain=new byte[n-28];
                    using var decrypt=Cipher(3);
                    decrypt.Decrypt(frame.AsSpan(0,12),frame.AsSpan(12,plain.Length),frame.AsSpan(^16),plain,challenge);
                    string title=Encoding.ASCII.GetString(plain,0,16);
                    if(!title.All(char.IsAsciiHexDigit) || plain[16]>2)throw new InvalidDataException();
                    string media=plain[16] switch{0=>"Installed",1=>"CTR card",_=>"DS card"};
                    byte[] save=plain[17..];
                    var meta=new LinkReceipt(title,"Dexarium Link 3DS",media,peer.ToString(),"",DateTimeOffset.UtcNow,Digest.Hash(save),"",false);
                    stage=$"Validating {media} · title {title} · {save.Length} bytes";
                    Trace(stage);
                    var vc=LinkTitles.VirtualConsole(title);
                    if(vc!=null && plain[16]!=0)throw new InvalidDataException("Virtual Console titles must use installed-save media.");
                    if(vc!=null)Trace($"VC {vc.Game} · file {vc.Filename} · expected {vc.Size} bytes; received {save.Length}");
                    var offer=Upload.Validate(plain[16]==2?"card.sav":vc?.Filename??"main",save,meta,adapter);
                    response=new byte[48];
                    using var ack=Cipher(4);
                    ack.Encrypt(frame.AsSpan(0,12),SHA256.HashData(offer.Save),response.AsSpan(0,32),response.AsSpan(32),challenge);
                    timeout.Token.ThrowIfCancellationRequested();
                    if(!Active){Reject(403,"Pairing or session unavailable");return;}
                    receipt=response;
                    delivery=hash;
                    pending=offer;
                    SetState(ReceptionState.Received,"Save received and verified · awaiting your approval");
                }
            }
            stage="Sending receipt or pairing reply";
            res.ContentLength=response.Length;
            await res.Body.WriteAsync(response,timeout.Token);
            Trace($"HTTP 200 · {response.Length}-byte reply written");
        }
        catch(AuthenticationTagMismatchException)
        {
            Reject(403,"Authentication tag mismatch");
            if(Interlocked.Increment(ref failures)>=5)lifetime.Cancel();
        }
        catch(Exception e) when(e is not OutOfMemoryException && !res.HasStarted)
        {
            Reject(400,Reason(e));
            Failed("The copy did not pass its safety checks. Your game is unchanged. Keep the original and review Advanced details before retrying.");
        }
        finally {Volatile.Write(ref busy,0);}
    }
}
