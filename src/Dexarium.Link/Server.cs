using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.SaveAdapters;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Dexarium.Link;

// One listener, one expiring pairing and one immutable delivery. No library or archive access.
public sealed partial class Server : IAsyncDisposable
{
    public const int Maximum=2*1024*1024;
    readonly ISaveAdapter adapter=new GameBoy(new PkhexEngine(),Registry.Default);
    readonly WebApplication app;
    readonly CancellationTokenSource lifetime=new();
    readonly IPAddress local;
    readonly int limit;
    readonly Task shutdown;
    int busy,failures;
    volatile Offer? pending;
    volatile string status="Waiting for Checkpoint";
    public Offer? Pending=>pending;
    public string Pin {get;}=RandomNumberGenerator.GetInt32(10000).ToString("D4",System.Globalization.CultureInfo.InvariantCulture);
    public DateTimeOffset Expires {get;}
    public bool Active=>Volatile.Read(ref failures)<5 && !lifetime.IsCancellationRequested && DateTimeOffset.UtcNow<Expires;
    public string Status=>Active?status:failures>=5?"Locked after five failed pairing attempts":"Session ended";
    public int Port=>new Uri(app.Urls.Single()).Port;

    static bool Private(IPAddress ip)=>ip.GetAddressBytes() is [10,_,_,_] or [192,168,_,_] or [172,>=16 and <=31,_,_];
    static IEnumerable<UnicastIPAddressInformation> Interfaces()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(i=>i.OperationalStatus==OperationalStatus.Up && i.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
        .SelectMany(i=>i.GetIPProperties().UnicastAddresses).Where(a=>Private(a.Address) && a.PrefixLength>=8);
    public static IPAddress[] Addresses()=>Interfaces().Select(a=>a.Address).Distinct().ToArray();

    bool Allowed(IPAddress? peer)
    {
        if(peer==null)return false;
        if(local.Equals(IPAddress.Loopback))return peer.Equals(local);
        if(!Private(peer))return false;
        return Interfaces().Any(a=>a.Address.Equals(local) &&
            new System.Net.IPNetwork(Mask(local,a.IPv4Mask),a.PrefixLength).Contains(peer));
    }
    static IPAddress Mask(IPAddress ip,IPAddress mask)=>new(ip.GetAddressBytes().Zip(mask.GetAddressBytes(),(a,b)=>(byte)(a&b)).ToArray());

    Server(WebApplication host,IPAddress address,int max,TimeSpan duration)
    {
        app=host;
        local=address;
        limit=max;
        Expires=DateTimeOffset.UtcNow+duration;
        lifetime.CancelAfter(duration);
        shutdown=StopWhenExpired();
    }

    public static async Task<Server> Start(IPAddress address,int port=8000,int max=Maximum,TimeSpan? lifetime=null,bool native=false,TimeProvider? pairingClock=null)
    {
        var duration=lifetime??TimeSpan.FromMinutes(5);
        bool loopback=address.Equals(IPAddress.Loopback);
        if(!loopback && !Addresses().Contains(address))throw new ArgumentException("Select an active private Wi-Fi or Ethernet address.");
        if((port<1024 && !(loopback && port==0)) || port>65535 || max is <32768 or >Maximum ||
            duration<=TimeSpan.Zero || duration>TimeSpan.FromMinutes(5))throw new ArgumentException("Invalid port, upload cap or session duration.");
        var builder=WebApplication.CreateEmptyBuilder(new WebApplicationOptions{Args=[]});
        builder.WebHost.UseKestrelCore().UseSockets().ConfigureKestrel(k=>{
            k.AddServerHeader=false;
            k.Limits.MaxConcurrentConnections=6;
            k.Limits.MaxRequestBodySize=max+Upload.Envelope;
            k.Limits.MaxRequestHeadersTotalSize=8192;
            k.Limits.RequestHeadersTimeout=TimeSpan.FromSeconds(8);
            k.Limits.KeepAliveTimeout=TimeSpan.FromSeconds(5);
            k.Listen(address,port,l=>l.Protocols=HttpProtocols.Http1);
        });
        builder.Services.AddRoutingCore();
        var host=builder.Build();
        var server=new Server(host,address,max,duration);
        if(native){server.codeClock=pairingClock??TimeProvider.System;server.codeStart=server.codeClock.GetTimestamp();server.EnableNative();}
        server.Trace(native?"Native 3DS receiver started":"Checkpoint receiver started");
        host.Run(server.Handle);
        try { await host.StartAsync(); if(native && !loopback)server.beacons=server.Discover(); return server; }
        catch { await server.DisposeAsync(); throw; }
    }

    async Task StopWhenExpired()
    {
        try { await Task.Delay(Timeout.Infinite,lifetime.Token); }
        catch(OperationCanceledException) { }
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try { await app.StopAsync(timeout.Token); }
        catch(OperationCanceledException) { }
        finally { await app.DisposeAsync(); }
    }

    public async ValueTask DisposeAsync()
    {
        if(!lifetime.IsCancellationRequested)await lifetime.CancelAsync();
        await shutdown;
        await beacons;
    }

    async Task Handle(HttpContext context)
    {
        bool ownsRequest=false;
        var req=context.Request;
        var res=context.Response;
        res.Headers.Connection="close";
        res.Headers.CacheControl="no-store";
        Task Json(object body)
        {
            var bytes=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(body);
            res.ContentType="application/json";
            res.ContentLength=bytes.Length;
            return res.Body.WriteAsync(bytes,context.RequestAborted).AsTask();
        }
        Task Fail(int code,string error)
        {
            Trace($"Receiver HTTP {code} · {error}");
            if(ownsRequest || Volatile.Read(ref busy)==0)Failed(error);
            res.StatusCode=code;
            return Json(new {ok=false,error});
        }
        if(!Active || !Allowed(context.Connection.RemoteIpAddress) || req.Headers.ContainsKey("Origin") ||
            req.Headers.ContainsKey("Forwarded") || req.Headers.ContainsKey("X-Forwarded-For"))
        { await Fail(403,"Session unavailable");return; }
        if(Native){await HandleNative(context);return;}
        if(req.Method=="GET" && req.Path=="/transfer/info")
        {
            await Json(new {device="PC",version="Dexarium Link 1",maxUploadBytes=limit,freeSpaceBytes=limit});
            return;
        }
        if(req.Method!="POST" || req.Path!="/transfer/upload"){await Fail(404,"Unknown route");return;}
        var token=req.Headers["X-CP-Token"].ToString();
        if(token.Length!=4 || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token),Encoding.ASCII.GetBytes(Pin)))
        {
            var attempts=Interlocked.Increment(ref failures);
            try { await Fail(403,"Invalid token"); }
            finally { if(attempts>=5)lifetime.Cancel(); }
            return;
        }
        if(req.ContentLength is not long size || size<=0){await Fail(411,"Length required");return;}
        if(size>limit+Upload.Envelope){await Fail(413,"Upload too large");return;}
        if(Interlocked.CompareExchange(ref busy,1,0)!=0){await Fail(409,"Busy");return;}
        ownsRequest=true;
        try
        {
            Trace($"Checkpoint upload · declared {size} bytes");
            SetState(ReceptionState.Receiving,"Receiving backup…");
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,context.RequestAborted);
            deadline.CancelAfter(TimeSpan.FromSeconds(60));
            var (name,bytes,receipt)=await Upload.Read(req,limit,deadline.Token);
            if(pending is {} prior)
            {
                if(prior.Receipt.PayloadHash!=receipt.PayloadHash || prior.Receipt.Sender!=receipt.Sender)
                { await Fail(409,"Start another session");return; }
            }
            else
            {
                Trace($"Validating Checkpoint backup · {bytes.Length} bytes");
                var offer=Upload.Validate(name,bytes,receipt,adapter);
                deadline.Token.ThrowIfCancellationRequested();
                if(!Active){await Fail(403,"Expired");return;}
                pending=offer;
            }
            await Json(new {ok=true,savedPath="Dexarium / Awaiting review"});
        }
        catch(OperationCanceledException){Trace("Checkpoint upload interrupted");Failed("Upload interrupted");context.Abort();}
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            Trace(Reason(ex));
            if(!res.HasStarted && !context.RequestAborted.IsCancellationRequested)
                await Fail(400,"Invalid or unsupported backup");
        }
        finally
        {
            if(pending!=null)SetState(ReceptionState.Received,"Save received and verified · awaiting your approval");
            else if(reception!=ReceptionState.Failed)Failed("Upload rejected · waiting for a valid save");
            Volatile.Write(ref busy,0);
        }
    }
}
