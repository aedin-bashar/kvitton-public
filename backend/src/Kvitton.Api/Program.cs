using Kvitton.Api.Hosting;
using Kvitton.Infrastructure.Identity;
using Kvitton.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddKvittonApi(builder.Configuration);

var app = builder.Build();

await DatabaseSchemaGuard.VerifyAsync(app.Services);

await IdentitySeeder.SeedAsync(app.Services);

app.UseKvittonApi();

app.Run();
