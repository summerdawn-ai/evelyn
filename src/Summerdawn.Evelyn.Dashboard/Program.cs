using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

using Summerdawn.Evelyn.Dashboard.DependencyInjection;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.AddEvelynDashboard();

await builder.Build().RunAsync();
