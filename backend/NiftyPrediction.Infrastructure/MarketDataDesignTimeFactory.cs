using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NiftyPrediction.Infrastructure;

public sealed class MarketDataDesignTimeFactory : IDesignTimeDbContextFactory<MarketDataDbContext>
{
    public MarketDataDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__MarketData")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=NiftyPrediction;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<MarketDataDbContext>().UseSqlServer(connection).Options;
        return new MarketDataDbContext(options);
    }
}
