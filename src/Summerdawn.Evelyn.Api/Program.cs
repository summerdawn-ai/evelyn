using Summerdawn.Evelyn.Api.DependencyInjection;
using Summerdawn.Evelyn.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEvelynServices(builder.Configuration);
builder.Services.AddEvelynApi(builder.Configuration);

var app = builder.Build();

app.MapEvelynApi();

await app.RunAsync();
