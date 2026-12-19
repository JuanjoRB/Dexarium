using System.Net;

namespace Dexarium.Link;

public static class ReceiveCommand
{
    public static async Task<int> Run(string[] args)
    {
        if(args.Length!=4 || !IPAddress.TryParse(args[1],out var address) || !int.TryParse(args[2],out int port) ||
            !Server.Addresses().Contains(address) || Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Usage in a terminal: --link LAN-IP PORT NEW-OUTPUT-DIRECTORY");
            return 2;
        }
        try
        {
            await using var server=await Server.Start(address,port);
            Console.WriteLine($"Dexarium Link · {address}:{server.Port} · PIN {server.Pin} · five minutes · trusted LAN only");
            while(server.Active && server.Pending==null)await Task.Delay(200);
            if(server.Pending is not {} offer)return 1;
            await server.DisposeAsync();
            var r=offer.Receipt;
            Console.WriteLine($"{r.TitleName} · {r.BackupName} · {offer.Report.Trainer} · {offer.Save.Length} bytes · {r.SaveHash}");
            Console.Write("Type SAVE to keep this backup locally: ");
            if(Console.ReadLine()!="SAVE")return 1;
            var folder=Path.GetFullPath(args[3]);
            if(Directory.Exists(folder))throw new IOException("Choose a new directory.");
            if(OperatingSystem.IsWindows())Directory.CreateDirectory(folder);
            else Directory.CreateDirectory(folder,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
            void Write(string name,byte[] bytes)
            {
                using var file=new FileStream(Path.Combine(folder,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
                file.Write(bytes);
            }
            Write("main",offer.Save);
            if(r.IsZip)Write("backup.zip",offer.Payload);
            Write("receipt.json",System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(r));
            return 0;
        }
        catch(Exception ex){ Console.Error.WriteLine(ex.Message);return 1; }
    }
}
