using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace ShopSphere.Infrastructure;

/// <summary>
/// Lets `dotnet ef migrations add` / `dotnet ef database update` build a DbContext without
/// spinning up the full Api host. Reads the same User Secrets store as ShopSphere.Api (shared
/// UserSecretsId), so no connection string is ever hardcoded or committed.
/// </summary>
public class ShopSphereDbContextFactory : IDesignTimeDbContextFactory<ShopSphereDbContext>
{
    public ShopSphereDbContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<ShopSphereDbContextFactory>()
            .AddEnvironmentVariables()
            .Build();

        var connectionString = SqlConnectionStringFactory.Build(configuration);

        var optionsBuilder = new DbContextOptionsBuilder<ShopSphereDbContext>();
        optionsBuilder.UseSqlServer(connectionString, sql => sql.EnableRetryOnFailure());

        return new ShopSphereDbContext(optionsBuilder.Options);
    }
}
