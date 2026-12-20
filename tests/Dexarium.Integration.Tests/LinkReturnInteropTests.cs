using System.Diagnostics;
using System.Net;
using Dexarium.Domain;
using Dexarium.Link;
using PKHeX.Core;

public class LinkReturnInteropTests
{
    [VirtualConsoleLinkTests.ConsoleWireTheory]
    [InlineData("0004000000055D00",GameVersion.X)] [InlineData("0004000000055E00",GameVersion.Y)]
    [InlineData("000400000011C400",GameVersion.OR)] [InlineData("000400000011C500",GameVersion.AS)]
    [InlineData("0004000000164800",GameVersion.SN)] [InlineData("0004000000175E00",GameVersion.MN)]
    [InlineData("00040000001B5000",GameVersion.US)] [InlineData("00040000001B5100",GameVersion.UM)]
    [InlineData("0004000000171000",GameVersion.RD)] [InlineData("0004000000171100",GameVersion.BU)]
    [InlineData("0004000000171200",GameVersion.YW)] [InlineData("0004000000172600",GameVersion.GD)]
    [InlineData("0004000000172700",GameVersion.SI)] [InlineData("0004000000172800",GameVersion.C)]
    public async Task NativeClientVerifiesEncryptedReturnAndStagingReceipt(string title,GameVersion game)
    {
        var layout=LinkReturnLayouts.Installed(title)!;
        var raw=layout.Code<=4?GenerationSixTests.Make(game):layout.Code<=8?GenerationSevenTests.Make(game):
            layout.Code<=11?Fixture.Make():[..TransferTests.Second(game==GameVersion.C),..Enumerable.Range(0,16).Select(i=>(byte)(0xC0+i))];
        if(game==GameVersion.YW){raw[0x29C3]=84;Fixture.Checksum(raw);}
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);
        server.QueueReturn(new(title,Digest.Hash(raw),raw));Assert.Equal(ReceptionState.Waiting,server.State);Assert.False(server.Paired);
        using var client=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/")};
        var start=new ProcessStartInfo(Environment.GetEnvironmentVariable("DEXARIUM_VECTOR")!){RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false};
        start.ArgumentList.Add("return");start.ArgumentList.Add(title);using var process=Process.Start(start)!;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));var input=process.StandardInput.BaseStream;var output=process.StandardOutput.BaseStream;
        async Task Exchange(string path,int size){
            var frame=new byte[size];await output.ReadExactlyAsync(frame,timeout.Token);
            var response=await client.PostAsync(path,new ByteArrayContent(frame),timeout.Token);response.EnsureSuccessStatusCode();
            await input.WriteAsync(await response.Content.ReadAsByteArrayAsync(timeout.Token),timeout.Token);await input.FlushAsync(timeout.Token);
        }
        try{
            await input.WriteAsync(Convert.FromHexString(server.PairCode),timeout.Token);await input.FlushAsync(timeout.Token);
            await Exchange("link/pair",28);await input.WriteAsync(raw,timeout.Token);await input.FlushAsync(timeout.Token);
            await Exchange("link/return",82);await Exchange("link/staged",108);
            await process.WaitForExitAsync(timeout.Token);Assert.Equal(0,process.ExitCode);Assert.True(server.ReturnStaged);Assert.Null(server.Pending);
            Assert.Contains(Digest.Hash(raw),server.DiagnosticLog);Assert.False(LinkReturnLayouts.LiveRestoreEnabled);
        }finally{if(!process.HasExited){process.Kill();await process.WaitForExitAsync();}}
    }
}
