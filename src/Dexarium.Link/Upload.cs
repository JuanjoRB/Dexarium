using System.IO.Compression;
using System.Text.Json;
using Dexarium.Domain;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace Dexarium.Link;

public sealed record Offer(string Filename,byte[] Save,byte[] Payload,Analysis Report,LinkReceipt Receipt,int ExtraFiles);

internal static class Upload
{
    internal const int Envelope=16384;
    sealed record Meta(string TitleId,string TitleName,string DataType,string BackupName,bool IsZip,
        long FileBytesTotal,string FileName,string Timestamp);
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web)
        {MaxDepth=4,AllowDuplicateProperties=false,PropertyNameCaseInsensitive=false};

    static bool Safe(string? name)=>!string.IsNullOrWhiteSpace(name) && name.Length<=180 &&
        name is not ("." or "..") && name==name.Trim() && !name.EndsWith('.') &&
        !name.Any(c=>char.IsControl(c) || c is '/' or '\\' or ':' || char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format);

    static async Task<byte[]> ReadBounded(Stream stream,int limit,CancellationToken token)
    {
        using var buffer=new MemoryStream();
        var chunk=new byte[8192];
        int n;
        while((n=await stream.ReadAsync(chunk,token))>0)
        {
            if(buffer.Length+n>limit)throw new InvalidDataException();
            buffer.Write(chunk,0,n);
        }
        return buffer.ToArray();
    }

    internal static async Task<(string Filename,byte[] Payload,LinkReceipt Receipt)> Read(HttpRequest req,int limit,CancellationToken token)
    {
        if(!MediaTypeHeaderValue.TryParse(req.ContentType,out var type) ||
           !type.MediaType.Equals("multipart/form-data",StringComparison.OrdinalIgnoreCase) ||
           HeaderUtilities.RemoveQuotes(type.Boundary).Value is not {Length:>0 and <=70} boundary ||
           boundary.Any(c=>c<'!' || c>'~'))throw new InvalidDataException();
        var reader=new MultipartReader(boundary,req.Body){HeadersCountLimit=8,HeadersLengthLimit=2048,BodyLengthLimit=limit};
        Meta? meta=null;
        byte[]? payload=null;
        while(await reader.ReadNextSectionAsync(token) is {} section)
        {
            if(!ContentDispositionHeaderValue.TryParse(section.ContentDisposition,out var part) ||
               !part.DispositionType.Equals("form-data",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            switch(HeaderUtilities.RemoveQuotes(part.Name).Value)
            {
                case "meta" when meta==null:
                    meta=JsonSerializer.Deserialize<Meta>(await ReadBounded(section.Body,4096,token),Json)??throw new InvalidDataException();
                    break;
                case "file" when payload==null && meta!=null:
                    if(!Safe(HeaderUtilities.RemoveQuotes(part.FileName).Value))throw new InvalidDataException();
                    payload=await ReadBounded(section.Body,limit,token);
                    break;
                default:throw new InvalidDataException();
            }
        }
        if(meta==null || payload==null || payload.Length==0 || meta.FileBytesTotal!=payload.Length ||
           meta.DataType!="save" || !Safe(meta.FileName) || !Safe(meta.BackupName) ||
           meta.TitleId is not {Length:0 or 16} || !meta.TitleId.All(char.IsAsciiHexDigit) ||
           meta.TitleName is not {Length:<=180} || meta.TitleName.Any(char.IsControl) ||
           meta.Timestamp is not {Length:<=80} || meta.Timestamp.Any(char.IsControl))throw new InvalidDataException();
        return (meta.FileName,payload,new(meta.TitleId,meta.TitleName,meta.BackupName,
            req.HttpContext.Connection.RemoteIpAddress!.ToString(),meta.Timestamp,DateTimeOffset.UtcNow,Digest.Hash(payload),"",meta.IsZip));
    }

    // No untrusted name is ever turned into a local path.
    static (string Name,byte[] Bytes,int Others) Unpack(byte[] payload)
    {
        using var zip=new ZipArchive(new MemoryStream(payload,false),ZipArchiveMode.Read);
        if(zip.Entries.Count is 0 or >32)throw new InvalidDataException();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int total=0,files=0;
        (string Name,byte[] Bytes)? candidate=null;
        foreach(var entry in zip.Entries)
        {
            var path=entry.FullName.Normalize();
            bool directory=path.EndsWith('/');
            if(directory)path=path[..^1];
            var parts=path.Split('/');
            int kind=(entry.ExternalAttributes>>16)&0xf000;
            if(parts.Length>6 || !parts.All(Safe) || !seen.Add(path) || entry.IsEncrypted ||
               kind!=0 && kind!=(directory?0x4000:0x8000) || (entry.ExternalAttributes&0x400)!=0 ||
               entry.Length<0 || entry.Length>Server.Maximum-total || directory && entry.Length!=0)
                throw new InvalidDataException();
            total+=(int)entry.Length;
            using var stream=entry.Open();
            var bytes=new byte[(int)entry.Length];
            stream.ReadExactly(bytes);
            if(stream.ReadByte()!=-1 || Crc(bytes)!=entry.Crc32)throw new InvalidDataException();
            if(directory)continue;
            files++;
            string name=parts[^1];
            if(!name.Equals("main",StringComparison.OrdinalIgnoreCase) &&
                Path.GetExtension(name).ToLowerInvariant() is not (".sav" or ".srm" or ".dsv" or ".dat"))continue;
            if(candidate!=null)throw new InvalidDataException();
            candidate=(name,bytes);
        }
        if(candidate is not {} save)throw new InvalidDataException();
        return (save.Name,save.Bytes,files-1);
    }

    static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc=uint.MaxValue;
        foreach(byte b in data)
        {
            crc^=b;
            for(int i=0;i<8;i++)crc=(crc>>1)^((crc&1)==0?0u:0xedb88320u);
        }
        return ~crc;
    }

    internal static Offer Validate(string name,byte[] payload,LinkReceipt receipt,ISaveAdapter adapter)
    {
        var (filename,save,others)=receipt.IsZip?Unpack(payload):(name,payload,0);
        LinkTitles.ValidateVirtualConsoleSize(receipt,save.Length);
        if(save.Length is <32768 or >524410 || filename.EndsWith(".dsv",StringComparison.OrdinalIgnoreCase) && save.Length!=524410)
            throw new InvalidDataException();
        var report=adapter.Read(save.ToArray());
        adapter.CheckTitle(report,LinkTitles.Game(receipt,report.Format));
        return new(filename,save,payload,report,receipt with {SaveHash=Digest.Hash(save)},others);
    }
}
