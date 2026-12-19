using System.Text.Json;

namespace Dexarium.Presentation;

// Local application preferences. Archive contents are never accessed here.
public sealed class RecentArchives(string directory)
{
    const int Maximum=12;
    readonly string file=Path.Combine(directory,"recent-archives.json");
    static StringComparer Paths=>OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
    public string? Error {get;private set;}

    public string[] Load()
    {
        try{
            if(!File.Exists(file))return [];
            if(new FileInfo(file).Length>65536)throw new InvalidDataException("Recent-file list is too large.");
            return (JsonSerializer.Deserialize<string[]>(File.ReadAllText(file))??[])
                .Where(p=>!string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p) &&
                    p.EndsWith(".dexarium",StringComparison.OrdinalIgnoreCase))
                .Distinct(Paths).Take(Maximum).ToArray();
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){
            Error="Recent files could not be read.";
            return [];
        }
    }

    public void Remember(string archive)
    {
        Error=null;
        string path=Path.GetFullPath(archive);
        if(!path.EndsWith(".dexarium",StringComparison.OrdinalIgnoreCase))return;
        var entries=new[]{path}.Concat(Load()).Distinct(Paths).Take(Maximum).ToArray();
        string temporary=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            Directory.CreateDirectory(directory);
            File.WriteAllText(temporary,JsonSerializer.Serialize(entries));
            File.Move(temporary,file,true);
            Error=null;
        }catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){
            Error="The archive opened, but recent files could not be saved.";
        }finally{
            try{if(File.Exists(temporary))File.Delete(temporary);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
    }
}
