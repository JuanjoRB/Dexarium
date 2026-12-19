using System.Diagnostics;
using System.Net;
using Dexarium.Link;

public class NativeLinkTests
{
    [Fact]
    public async Task NativeOnlyRejectsLegacyAndLocks()
    {
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);
        using var client=Connect(server);
        Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("transfer/info")).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge,(await client.PostAsync("link/save",new ByteArrayContent(new byte[524334]))).StatusCode);
        for(int i=0;i<5;i++)
            Assert.Equal(HttpStatusCode.Forbidden,(await client.PostAsync("link/pair",new ByteArrayContent(new byte[28]))).StatusCode);
        Assert.False(server.Active);
        Assert.Null(server.Pending);
    }

    [Fact]
    public async Task BusyRequestDoesNotReplaceReceivingNotice()
    {
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);
        using var client=Connect(server);
        using(var partial=new System.Net.Sockets.TcpClient()){
            await partial.ConnectAsync(IPAddress.Loopback,server.Port);
            await partial.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes(
                "POST /link/save HTTP/1.1\r\nHost: localhost\r\nContent-Length: 32813\r\n\r\nx"));
            for(int i=0;i<100 && server.State!=ReceptionState.Receiving;i++)await Task.Delay(10);
            Assert.Equal(ReceptionState.Receiving,server.State);
            var busy=await client.PostAsync("link/pair",new ByteArrayContent(new byte[28]));
            Assert.Equal(HttpStatusCode.Conflict,busy.StatusCode);
            Assert.Equal(ReceptionState.Receiving,server.State);
        }
        for(int i=0;i<100 && server.State==ReceptionState.Receiving;i++)await Task.Delay(10);
        Assert.Equal(ReceptionState.Failed,server.State);
        Assert.Null(server.Pending);
    }

    static HttpClient Connect(Server server)=>new(new HttpClientHandler{UseProxy=false}){
        BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/")};

    public sealed class WireFactAttribute:FactAttribute
    {
        public WireFactAttribute()
        {
            if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DEXARIUM_VECTOR")))
                Skip="Set DEXARIUM_VECTOR to the compiled client harness";
        }
    }

    [WireFact]
    public Task ConsoleWireInterop()=>Interop(false,false);

    [WireFact]
    public Task ManualTransferAcrossRotation()=>Interop(true,false);

    [WireFact]
    public Task ExpiredManualProofRejected()=>Interop(true,true);

    sealed class Clock:TimeProvider
    {
        public long Seconds;
        public override long TimestampFrequency=>1;
        public override long GetTimestamp()=>Seconds;
    }

    static async Task Interop(bool manual,bool expire)
    {
        var path=Environment.GetEnvironmentVariable("DEXARIUM_VECTOR");
        var clock=new Clock();
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true,pairingClock:clock);
        using var client=Connect(server);
        using var proc=Process.Start(new ProcessStartInfo(path!,manual?"manual":""){RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false})!;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var input=proc.StandardInput.BaseStream;
        var output=proc.StandardOutput.BaseStream;
        var pin=server.ManualCode;
        if(manual){
            Assert.Matches("^[0-9]{6}$",pin);
            await input.WriteAsync(System.Text.Encoding.ASCII.GetBytes(pin),timeout.Token);
            byte[] start=new byte[256];
            await output.ReadExactlyAsync(start,timeout.Token);
            var challenge=await client.PostAsync("link/manual",new ByteArrayContent(start));
            await input.WriteAsync(await challenge.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(),timeout.Token);
        }else await input.WriteAsync(Convert.FromHexString(server.PairCode),timeout.Token);
        byte[] request=new byte[28];
        await output.ReadExactlyAsync(request,timeout.Token);
        clock.Seconds=59;
        Assert.Equal(pin,server.ManualCode);
        if(expire)clock.Seconds++;
        var proof=await client.PostAsync(manual?"link/confirm":"link/pair",new ByteArrayContent(request));
        clock.Seconds=60;
        Assert.NotEqual(pin,server.ManualCode);
        if(expire){
            Assert.Equal(HttpStatusCode.Forbidden,proof.StatusCode);
            Assert.False(server.Paired);
            Assert.Equal(ReceptionState.Failed,server.State);
            proc.Kill();
            return;
        }
        await input.WriteAsync(await proof.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(),timeout.Token);
        Assert.Equal(ReceptionState.Connected,server.State);
        Assert.Contains("Connected",server.Notice);
        var raw=GenerationSevenTests.Make(PKHeX.Core.GameVersion.SN);
        Assert.Equal(0x6BE00,raw.Length);
        await input.WriteAsync(raw,timeout.Token);
        byte[] frame=new byte[raw.Length+45];
        await output.ReadExactlyAsync(frame,timeout.Token);
        Task<HttpResponseMessage> Send()=>client.PostAsync("link/save",new ByteArrayContent(frame));
        frame[55]^=1;
        Assert.Equal(HttpStatusCode.Forbidden,(await Send()).StatusCode);
        Assert.Null(server.Pending);
        Assert.Equal(ReceptionState.Failed,server.State);
        frame[55]^=1;
        var receipt=await (await Send()).EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync();
        var offer=server.Pending!;
        Assert.Equal(raw,offer.Save);
        Assert.Equal(ReceptionState.Received,server.State);
        Assert.Contains("verified",server.Notice);
        Assert.Contains("Authentication tag mismatch",server.DiagnosticLog);
        Assert.Contains($"Validating Installed · title 0004000000164800 · {raw.Length} bytes",server.DiagnosticLog);
        Assert.DoesNotContain(server.PairCode,server.DiagnosticLog);
        Assert.Equal(receipt,await (await Send()).Content.ReadAsByteArrayAsync());
        frame[0]^=1;
        Assert.Equal(HttpStatusCode.Conflict,(await Send()).StatusCode);
        Assert.Same(offer,server.Pending);
        Assert.Equal(ReceptionState.Received,server.State);
        await input.WriteAsync(receipt,timeout.Token);
        await proc.WaitForExitAsync(timeout.Token);
        Assert.Equal(0,proc.ExitCode);
    }
}
