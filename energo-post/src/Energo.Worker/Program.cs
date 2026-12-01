using Energo.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration["ConnectionStrings:Database"] ?? throw new InvalidOperationException("ConnectionStrings:Database is required."));
builder.Services.AddExchangeMaintenanceWorker();
builder.Services.AddCalculationWorker(builder.Configuration.GetValue<Guid?>("Calculation:InvalidationServiceSubjectId"));
await builder.Build().RunAsync();
