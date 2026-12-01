using Energo.Infrastructure;
using Energo.Infrastructure.Identity;
using Energo.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration["ConnectionStrings:Database"] ?? throw new InvalidOperationException("ConnectionStrings:Database is required."));
using var host = builder.Build();
await using var scope = host.Services.CreateAsyncScope();
var db = scope.ServiceProvider.GetRequiredService<EnergoDbContext>();
await db.Database.MigrateAsync();
var bootstrapEmail = builder.Configuration["BootstrapAdministrator:Email"];
var bootstrapPassword = builder.Configuration["BootstrapAdministrator:Password"];
var hasBootstrapEmail = !string.IsNullOrWhiteSpace(bootstrapEmail);
var hasBootstrapPassword = !string.IsNullOrEmpty(bootstrapPassword);
if (hasBootstrapEmail && hasBootstrapPassword)
    await scope.ServiceProvider.GetRequiredService<AdministratorBootstrap>()
        .EnsureFirstUserAsync(bootstrapEmail!, bootstrapPassword!);
else if (hasBootstrapEmail || hasBootstrapPassword)
    throw new InvalidOperationException("Both BootstrapAdministrator:Email and BootstrapAdministrator:Password are required.");
if (builder.Configuration.GetValue<bool>("DemoData:Enabled"))
{
    if (!hasBootstrapEmail) throw new InvalidOperationException("Demo seeding requires a configured bootstrap administrator email.");
    await using var seedScope = host.Services.CreateAsyncScope();
    await ActivatorUtilities.CreateInstance<Energo.Infrastructure.Demo.DemoDataSeeder>(seedScope.ServiceProvider)
        .SeedAsync(builder.Configuration["DemoData:File"] ?? Path.Combine(AppContext.BaseDirectory, "demo", "network.json"), bootstrapEmail!);
}
Console.WriteLine("Database migrations applied.");
