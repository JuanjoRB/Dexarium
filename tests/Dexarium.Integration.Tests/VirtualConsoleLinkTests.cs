using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Link;
using Dexarium.SaveAdapters;

public class VirtualConsoleLinkTests
{
    public sealed class ConsoleWireTheoryAttribute:TheoryAttribute
    {
        public ConsoleWireTheoryAttribute(){if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DEXARIUM_VECTOR")))Skip="Build clients/3ds/build/vector and set DEXARIUM_VECTOR for native VC interoperability.";}
    }
    public static IEnumerable<object[]> Titles()=>new[]{
        ("0004000000171000","Red"),("0004000000171100","Blue"),("0004000000171200","Yellow"),
        ("0004000000172600","Gold"),("0004000000172700","Silver"),("0004000000172800","Crystal")}.Select(t=>new object[]{t.Item1,t.Item2});
    static byte[] Save(string game)
    {
        var bytes=game is "Red" or "Blue" or "Yellow"?Fixture.Make():TransferTests.Second(game=="Crystal");
        if(game=="Yellow"){bytes[0x29C3]=84;Fixture.Checksum(bytes);}
        return game is "Red" or "Blue" or "Yellow"?bytes:[..bytes,..Enumerable.Range(0,16).Select(i=>(byte)(0xA0+i))];
    }
    static HttpClient Client(Server server)=>new(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/")};
    static byte[] Frame(byte role,byte[] code,byte[] nonce,byte[] data,byte[]? binding=null)
    {
        var key=SHA256.HashData(new[]{role}.Concat(code).ToArray());var frame=new byte[data.Length+28];nonce.CopyTo(frame,0);
        using var cipher=new ChaCha20Poly1305(key);
        cipher.Encrypt(nonce,data,frame.AsSpan(12,data.Length),frame.AsSpan(12+data.Length),binding??[]);
        return frame;
    }
    [ConsoleWireTheory]
    [MemberData(nameof(Titles))]
    public async Task FullConsoleEnvelopeImportsReopensAndExportsEveryByte(string title,string game)
    {
        string? vector=Environment.GetEnvironmentVariable("DEXARIUM_VECTOR");Assert.False(string.IsNullOrEmpty(vector),"Set DEXARIUM_VECTOR to clients/3ds/build/vector for VC interoperability tests.");
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);using var client=Client(server);
        var start=new ProcessStartInfo(vector!){RedirectStandardInput=true,RedirectStandardOutput=true,UseShellExecute=false};start.ArgumentList.Add("vc");start.ArgumentList.Add(title);
        using var process=Process.Start(start)!;using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var input=process.StandardInput.BaseStream;var output=process.StandardOutput.BaseStream;
        try{
            await input.WriteAsync(Convert.FromHexString(server.PairCode),timeout.Token);
            var pair=new byte[28];await output.ReadExactlyAsync(pair,timeout.Token);
            var proof=await client.PostAsync("link/pair",new ByteArrayContent(pair));
            await input.WriteAsync(await proof.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync(),timeout.Token);
            var raw=Save(game);var layout=LinkTitles.VirtualConsole(title)!;Assert.Equal(layout.Size,raw.Length);
            await input.WriteAsync(raw,timeout.Token);var wire=new byte[raw.Length+45];await output.ReadExactlyAsync(wire,timeout.Token);
            var response=await client.PostAsync("link/save",new ByteArrayContent(wire));
            var receipt=await response.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync();
            var offer=Assert.IsType<Offer>(server.Pending);Assert.Equal("sav.dat",offer.Filename);Assert.Equal(raw,offer.Save);
            Assert.Equal(Digest.Hash(raw),offer.Receipt.SaveHash);Assert.Equal(game,LinkTitles.Game(offer.Receipt,offer.Report.Format));
            Assert.Contains($"expected {raw.Length} bytes; received {raw.Length}",server.DiagnosticLog);
            Assert.Equal(receipt,await (await client.PostAsync("link/save",new ByteArrayContent(wire))).Content.ReadAsByteArrayAsync());
            await input.WriteAsync(receipt,timeout.Token);await process.WaitForExitAsync(timeout.Token);Assert.Equal(0,process.ExitCode);
            var folder=Directory.CreateTempSubdirectory();
            try{
                var engine=new PkhexEngine();var library=new Library(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
                var archive=Path.Combine(folder.FullName,"vc.dexarium");library.Open(archive,true);
                Assert.Null(library.ImportReceived(offer.Filename,offer.Save,offer.Receipt));library.Close();library.Open(archive,false);
                var saved=Assert.Single(library.Current!.Saves);Assert.Equal(raw,saved.Bytes);Assert.Equal(game,saved.Info.Game);
                var export=Path.Combine(folder.FullName,"original.dat");library.Export(saved,export);
                Assert.Equal(raw,File.ReadAllBytes(export));Assert.Equal(offer.Receipt.SaveHash,Digest.Hash(File.ReadAllBytes(export)));
                if(raw.Length==32784){
                    var box=library.CreateBox("VC suffix regression");var capture=library.WorkingSource(saved.Info.Id).First(c=>c.Source!.Box>0).Capture!.Value;
                    library.MoveFromSave([capture],box);
                    var working=library.Current!.Saves.Single().WorkingBytes!;Assert.Equal(32784,working.Length);
                    Assert.Equal(raw[32768..],working[32768..]);Assert.Equal(raw,library.Current.Saves.Single().Bytes);
                    library.Close();library.Open(archive,false);
                    var workingExport=Path.Combine(folder.FullName,"working.dat");library.ExportWorking(saved.Info.Id,workingExport);
                    Assert.Equal(raw[32768..],File.ReadAllBytes(workingExport)[32768..]);
                }
            }finally{folder.Delete(true);}
        }finally{if(!process.HasExited){process.Kill();await process.WaitForExitAsync();}}
    }
    [Theory]
    [MemberData(nameof(Titles))]
    public async Task UnexpectedSizeRejectedByReceiverAndImportWithoutTruncation(string title,string game)
    {
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);using var client=Client(server);
        var code=Convert.FromHexString(server.PairCode);var binding=new byte[12];binding[0]=1;
        Assert.Equal(HttpStatusCode.OK,(await client.PostAsync("link/pair",new ByteArrayContent(Frame(1,code,binding,[])))).StatusCode);
        var raw=Save(game);int size=raw.Length==32784?32768:32784;var wrong=new byte[size];raw.AsSpan(0,Math.Min(size,raw.Length)).CopyTo(wrong);
        var plain=Encoding.ASCII.GetBytes(title).Concat(new byte[]{0}).Concat(wrong).ToArray();
        var nonce=new byte[12];nonce[0]=2;
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsync("link/save",new ByteArrayContent(Frame(3,code,nonce,plain,binding)))).StatusCode);
        Assert.Null(server.Pending);Assert.Contains($"complete {raw.Length}-byte",server.DiagnosticLog);
        var folder=Directory.CreateTempSubdirectory();
        try{
            var engine=new PkhexEngine();var library=new Library(Fixture.Store,new GameBoy(engine,Registry.Default),engine);library.Open(Path.Combine(folder.FullName,"reject.dexarium"),true);
            var receipt=new LinkReceipt(title,"Dexarium Link 3DS","Installed","127.0.0.1","",DateTimeOffset.UtcNow,Digest.Hash(wrong),"",false);
            Assert.Throws<InvalidDataException>(()=>library.ImportReceived("sav.dat",wrong,receipt));Assert.Empty(library.Current!.Saves);
        }finally{folder.Delete(true);}
    }
}
