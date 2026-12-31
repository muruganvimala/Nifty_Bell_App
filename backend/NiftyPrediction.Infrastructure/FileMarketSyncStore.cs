using System.Text.Json;
using NiftyPrediction.Application;

namespace NiftyPrediction.Infrastructure;

public sealed class FileMarketSyncStore(string directory):IMarketSyncStore
{
    private readonly SemaphoreSlim gate=new(1,1);
    private static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web){WriteIndented=true};
    public string DirectoryPath {get;}=Path.GetFullPath(directory);
    private string PathFor(string id,string prefix)
    {
        if(!Guid.TryParseExact(id,"N",out _))throw new ArgumentException("Invalid sync identity.");
        return Path.Combine(DirectoryPath,prefix+id+".json");
    }
    private async Task Write<T>(string path,T value,CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            Directory.CreateDirectory(DirectoryPath);var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                await using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,16384,FileOptions.WriteThrough))
                {await JsonSerializer.SerializeAsync(stream,value,Json,ct);await stream.FlushAsync(ct);stream.Flush(true);}
                File.Move(temp,path,true);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }finally{gate.Release();}
    }
    public Task SavePreview(MarketSyncPreview preview,CancellationToken ct)=>Write(PathFor(preview.Id,"preview-"),preview,ct);
    public async Task<MarketSyncPreview?> Preview(string id,CancellationToken ct)
    {
        await gate.WaitAsync(ct);try{var path=PathFor(id,"preview-");return File.Exists(path)?JsonSerializer.Deserialize<MarketSyncPreview>(await File.ReadAllTextAsync(path,ct),Json):null;}finally{gate.Release();}
    }
    public Task Save(MarketSyncJob job,CancellationToken ct)=>Write(PathFor(job.Id,"job-"),job,ct);
    public async Task<MarketSyncJob[]> History(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if(!Directory.Exists(DirectoryPath))return [];
            List<MarketSyncJob> jobs=[];
            foreach(var path in Directory.EnumerateFiles(DirectoryPath,"job-*.json"))jobs.Add(JsonSerializer.Deserialize<MarketSyncJob>(await File.ReadAllTextAsync(path,ct),Json)!);
            return jobs.OrderByDescending(j=>j.CreatedUtc).ToArray();
        }finally{gate.Release();}
    }
}
