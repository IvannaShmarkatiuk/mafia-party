using System.Text.Json.Serialization;
using Mafia.Server;
using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<RoomRegistry>();
builder.Services.AddSingleton<RoomNotifier>();
builder.Services.AddHostedService<GameClock>();
builder.Services
    .AddSignalR(options => options.AddFilter<GameRuleFilter>())
    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    // Browsers must ask whether a file has changed. Otherwise an old page talks to a new server after a deploy.
    OnPrepareResponse = file => file.Context.Response.Headers.CacheControl = "no-cache"
});
app.MapHub<GameHub>("/game");
app.Run();
