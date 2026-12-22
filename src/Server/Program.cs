using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nagi.Core;
using Nagi.Server;
using Nagi.Storage;

try
{
    var options = Options.Parse(args);
    var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions
    {
        Args = [], ContentRootPath = AppContext.BaseDirectory, EnvironmentName = Environments.Production
    });
    builder.Configuration.Sources.Clear();
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(server =>
    {
        server.AddServerHeader = false;
        server.Limits.MaxRequestBodySize = 262144;
        server.Limits.MaxConcurrentConnections = 64;
        server.Limits.MaxConcurrentUpgradedConnections = 16;
        server.Listen(IPAddress.Loopback, options.Port);
        if (options.Viewer.Enabled) server.Listen(IPAddress.Parse(options.Viewer.BindAddress!), options.Viewer.Port);
    });
    builder.Services.ConfigureHttpJsonOptions(json =>
    {
        json.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        json.SerializerOptions.MaxDepth = Wire.Json.MaxDepth;
        json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
    });
    builder.Services.AddSingleton(options);
    builder.Services.AddSingleton(_ => new Journal(options.DataDirectory, options.Mode));
    builder.Services.AddSingleton<Live>();
    builder.Services.AddSingleton<LayoutStore>();
    builder.Services.AddSingleton<Streaming>();
    builder.Services.AddSingleton<Archive>();
    builder.Services.AddHostedService<CaptureService>();
    var app = builder.Build();
    app.UseRouting();
    app.Use((ctx, next) => Access.Filter(ctx, options, next));
    app.UseWebSockets(new() { KeepAliveInterval = TimeSpan.FromSeconds(15) });
    Api.Register(app);
    app.Lifetime.ApplicationStarted.Register(() =>
        Console.WriteLine($"Nagi Motorsport | {options.Mode} | http://127.0.0.1:{options.Port}/dashboard"));
    await app.RunAsync();
    return 0;
}
catch (Exception ex)
{
    // Logs should remain safe to share without revealing a data directory or a machine identifier.
    Console.Error.WriteLine(ex switch
    {
        ArgumentException or JsonException or FormatException => "Check the local configuration, data path and arguments.",
        IOException => "Unable to open the data directory or port. Check for another instance.",
        UnauthorizedAccessException => "Access denied. Check access to the private data directory.",
        _ => $"Startup failed ({ex.GetType().Name})."
    });
    return 1;
}
