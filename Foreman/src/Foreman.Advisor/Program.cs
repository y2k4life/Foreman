using System.Diagnostics;
using Foreman.Advisor;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;

// Foreman.Advisor: MCP server over the running game, read through the Foreman mod: the game data (recipes,
// products, buildings, research) and the live base.
//   (no arguments)      stdio: the AI app starts this exe and talks to it over stdin/stdout.
//   --http [port]       HTTP: run it yourself; it listens on http://localhost:<port>/mcp (default 3074) and the AI
//                       app connects by URL. Stateless: each request stands alone, no session.
// Each question (tool call) is logged with its time to stderr: the console window in HTTP mode, the AI app's MCP log
// in stdio mode. stdout carries the protocol in stdio mode, so nothing else may write there.
int httpAt = Array.IndexOf(args, "--http");
if (httpAt < 0)
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
    AddForeman(builder.Services).WithStdioServerTransport();
    await builder.Build().RunAsync();
    return;
}

int port = httpAt + 1 < args.Length && int.TryParse(args[httpAt + 1], out int p) ? p : 3074;
var web = WebApplication.CreateBuilder();
web.Logging.ClearProviders();
web.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
web.Logging.SetMinimumLevel(LogLevel.Warning);
// Only this computer can connect.
web.WebHost.UseUrls($"http://localhost:{port}");
AddForeman(web.Services).WithHttpTransport(o => o.Stateless = true);
var app = web.Build();
app.MapMcp("/mcp");
Console.Error.WriteLine($"Foreman advisor listening on http://localhost:{port}/mcp");
Console.Error.WriteLine("Add that URL to your AI app as an MCP server (HTTP). Close this window or press Ctrl+C to stop.");
await app.RunAsync();

static IMcpServerBuilder AddForeman(IServiceCollection services)
{
    services.AddSingleton(new DataStore());
    return services
        .AddMcpServer()
        .WithToolsFromAssembly()
        .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (context, cancellationToken) =>
        {
            var watch = Stopwatch.StartNew();
            string tool = context.Params?.Name ?? "?";
            try
            {
                CallToolResult result = await next(context, cancellationToken);
                string outcome = result.IsError == true ? "error" : "ok";
                Console.Error.WriteLine($"{DateTime.Now:HH:mm:ss} {tool} {outcome} {watch.ElapsedMilliseconds} ms");
                return result;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"{DateTime.Now:HH:mm:ss} {tool} failed {watch.ElapsedMilliseconds} ms: {ex.Message}");
                throw;
            }
        }));
}
