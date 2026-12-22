using System.Net;
using System.Text.Json;

namespace Nagi.Server;

internal sealed record ViewerEndpoint;

public static class Access
{
    private const string Marker = "X-Nagi-Request";

    public static bool Allowed(Options options, ConnectionInfo socket, HttpRequest r, bool viewerRoute)
    {
        if (socket.RemoteIpAddress == null || socket.LocalIpAddress == null) return false;
        var host = r.Host.Host;
        if (r.Host.Port != socket.LocalPort) return false;
        bool read = HttpMethods.IsGet(r.Method) || HttpMethods.IsHead(r.Method);
        if (socket.LocalPort == options.Port)
        {
            if (!IPAddress.IsLoopback(socket.LocalIpAddress) || !IPAddress.IsLoopback(socket.RemoteIpAddress) ||
                host is not ("127.0.0.1" or "localhost")) return false;
            if (!read && r.Headers[Marker] != "local") return false;
        }
        else
        {
            var lan = options.Viewer;
            if (!lan.Enabled || !viewerRoute || !read || socket.LocalPort != lan.Port ||
                socket.LocalIpAddress.ToString() != lan.BindAddress || host != lan.BindAddress ||
                socket.RemoteIpAddress.ToString() != lan.ViewerAddress) return false;
        }

        if (r.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site != "same-origin" && site != "none")
            return false;
        return !r.Headers.TryGetValue("Origin", out var origin) || origin == "http://" + r.Host.Value;
    }

    public static async Task Filter(HttpContext context, Options options, RequestDelegate next)
    {
        var h = context.Response.Headers;
        h.CacheControl = "no-store";
        h.XContentTypeOptions = "nosniff";
        h.XFrameOptions = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h["Cross-Origin-Resource-Policy"] = "same-origin";
        try
        {
            if (!Allowed(options, context.Connection, context.Request,
                    context.GetEndpoint()?.Metadata.GetMetadata<ViewerEndpoint>() != null))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            h.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
                "font-src 'self'; img-src 'self' data:; connect-src 'self' ws://" + context.Request.Host.Value +
                "; base-uri 'none'; object-src 'none'; frame-ancestors 'none'; form-action 'none'";
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (context.Response.HasStarted) { context.Abort(); return; }
            var (status, code) = e switch
            {
                BadHttpRequestException bad => (bad.StatusCode, "InvalidRequest"),
                JsonException or ArgumentException => (400, "InvalidRequest"),
                InvalidOperationException => (409, "StateConflict"),
                InvalidDataException or EndOfStreamException or FileNotFoundException => (422, "IntegrityError"),
                _ => (500, "OperationFailed")
            };
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new { error = code });
        }
    }
}
