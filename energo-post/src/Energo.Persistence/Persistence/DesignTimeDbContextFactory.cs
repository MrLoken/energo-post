using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
namespace Energo.Persistence;
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<EnergoDbContext>
{
    public EnergoDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Database")
            ?? "Host=localhost;Port=5432;Database=energo;Username=energo";
        return new(new DbContextOptionsBuilder<EnergoDbContext>().UseNpgsql(connection).Options);
    }
}
