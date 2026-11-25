using Flowchemy.Infrastructure;
using Flowchemy.Web.Hosting;

var builder = WebApplication.CreateBuilder(args);
builder.AddFlowchemy();

var app = builder.Build();
await app.Services.InitializeFlowchemyStorageAsync();
app.UseFlowchemy();
await app.RunAsync();

/// <summary>The web host's entry point. Public so the integration tests can start it with WebApplicationFactory.</summary>
public sealed partial class Program;
