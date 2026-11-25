using System.Diagnostics.CodeAnalysis;
using Flowchemy.Web.Client;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthenticationStateDeserialization();
builder.Services.AddFlowchemyClient(new Uri(builder.HostEnvironment.BaseAddress));

await builder.Build().RunAsync();

/// <summary>The WebAssembly entry point; it registers the services <see cref="ClientServiceCollectionExtensions"/> tests cover.</summary>
[ExcludeFromCodeCoverage(Justification = "Bootstrap code that runs only in the browser.")]
internal sealed partial class Program;
