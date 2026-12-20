using System.Diagnostics;
using System.Net;
using Dexarium.Domain;
using Dexarium.Link;
using PKHeX.Core;

public class ExistingLinkInteropTests
{
    public static IEnumerable<object[]> Titles()=>LinkReturnLayouts.TitleIds.Select(t=>new object[]{t});
    [VirtualConsoleLinkTests.ConsoleWireTheory]
    [MemberData(nameof(Titles))]
    public async Task EveryInstalledLayoutReceivesWithoutInventingOriginalHistory(string title)
    {
        var layout=LinkReturnLayouts.Installed(title)!;GameVersion[] games=[GameVersion.X,GameVersion.Y,GameVersion.OR,GameVersion.AS,GameVersion.SN,GameVersion.MN,GameVersion.US,GameVersion.UM];
        byte[] raw=layout.Code<=4?GenerationSixTests.Make(games[layout.Code-1]):layout.Code<=8?GenerationSevenTests.Make(games[layout.Code-1]):
            layout.Code<=11?Fixture.Make():[..TransferTests.Second(layout.Code==14),..new byte[16]];
        if(layout.Code==11){raw[0x29C3]=84;Fixture.Checksum(raw);}
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);server.QueueReturn(LinkReturnCopy.Existing(title,raw));
        using var client=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/")};
        var start=new ProcessStartInfo(Environment.GetEnvironmentVariable("DEXARIUM_VECTOR")!){RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false};
        start.ArgumentList.Add("receive");start.ArgumentList.Add(title);using var process=Process.Start(start)!;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));var input=process.StandardInput.BaseStream;var output=process.StandardOutput.BaseStream;
        async Task Exchange(string path,int size){var frame=new byte[size];await output.ReadExactlyAsync(frame,timeout.Token);var reply=await client.PostAsync(path,new ByteArrayContent(frame),timeout.Token);
            await input.WriteAsync(await reply.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(timeout.Token),timeout.Token);await input.FlushAsync(timeout.Token);}
        try{
            await input.WriteAsync(Convert.FromHexString(server.PairCode),timeout.Token);await input.FlushAsync(timeout.Token);await Exchange("link/pair",28);
            // A separate current-console fingerprint: history is explicitly unknown.
            var current=raw.ToArray();current[^1]^=1;await input.WriteAsync(current,timeout.Token);await input.FlushAsync(timeout.Token);
            await Exchange("link/receive",82);await Exchange("link/staged",108);await process.WaitForExitAsync(timeout.Token);
            Assert.Equal(0,process.ExitCode);Assert.True(server.ReturnStaged);Assert.False(server.Outgoing!.OriginalKnown);
            Assert.Equal(raw,server.Outgoing.CopyBytes());Assert.False(LinkReturnLayouts.LiveRestoreEnabled);
        }finally{if(!process.HasExited){process.Kill();await process.WaitForExitAsync();}}
    }
}
