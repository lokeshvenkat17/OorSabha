using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace Villora.Api.Hosting;

/// <summary>
/// Serves the exported resident web app from the API's own address, so browser session cookies stay same-origin
/// (they are never sent cross-origin). Configure <c>Hosting:WebAppPath</c>: relative to the API project locally
/// (for example <c>../../../../apps/mobile/dist</c>) or an absolute path in the container. API routes keep their own
/// 404 problems; any other unknown path loads the app. Fingerprinted bundles are cached for a year; index.html is
/// always revalidated so a new deploy is picked up.
/// </summary>
public static class WebApp
{
    public const string PathKey = "Hosting:WebAppPath";

    public static void MapWebApp(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var configured = app.Configuration[PathKey];
        if (string.IsNullOrWhiteSpace(configured))
        {
            return;
        }

        var root = Path.GetFullPath(configured, app.Environment.ContentRootPath);
        var index = Path.Combine(root, "index.html");
        if (!File.Exists(index))
        {
            if (!app.Environment.IsDevelopment())
            {
                throw new InvalidOperationException($"{PathKey} is set but {index} does not exist.");
            }

            return;
        }

        var files = new PhysicalFileProvider(root);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = files,
            OnPrepareResponse = context => SetHeaders(context.Context, context.File.Name),
        });
        // The resident SPA fallback also matches extensionless paths, including /admin/.
        // Serve the separate Next export explicitly; never substitute the Expo index for an admin page.
        var adminIndex = Path.Combine(root, "admin", "index.html");
        if (File.Exists(adminIndex))
        {
            app.MapGet("/admin", (HttpContext context) =>
            {
                SetHeaders(context, "index.html");
                return Results.File(adminIndex, "text/html; charset=utf-8");
            }).ExcludeFromDescription();
        }

        app.MapFallback(async context =>
        {
            if (context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase)
                || !HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            SetHeaders(context, "index.html");
            context.Response.ContentType = "text/html; charset=utf-8";
            await context.Response.SendFileAsync(index);
        });
    }

    private static void SetHeaders(HttpContext context, string fileName)
    {
        var headers = context.Response.Headers;
        var fingerprinted = context.Request.Path.StartsWithSegments("/_expo/static", StringComparison.Ordinal);
        headers.CacheControl = fingerprinted ? "public, max-age=31536000, immutable" : "no-cache";
        if (fileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
        {
            // The app must not be framed by another site (clickjacking on sign-in and ordering).
            headers.ContentSecurityPolicy = "frame-ancestors 'none'";
            headers.XFrameOptions = "DENY";
        }
    }
}

/// <summary>
/// Behind a TLS-terminating proxy (Render), trust exactly one hop of X-Forwarded-For/Proto when
/// <c>Hosting:TrustForwardedHeaders</c> is true. With a limit of one, ASP.NET takes the entry the proxy appended, so a
/// client cannot spoof its address by sending its own header. This makes the same-origin check see https and gives
/// each visitor its own rate-limit bucket. Leave it off when the API is reached directly.
/// </summary>
public static class ForwardedHeadersSetup
{
    public const string TrustKey = "Hosting:TrustForwardedHeaders";

    public static void UseVilloraForwardedHeaders(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        if (!app.Configuration.GetValue<bool>(TrustKey))
        {
            return;
        }

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = 1,
        };
        // The proxy's own addresses are not published, so any single hop is accepted; ForwardLimit bounds it.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        app.UseForwardedHeaders(options);
        app.Use(async (context, next) =>
        {
            if (context.Request.IsHttps)
            {
                context.Response.Headers.StrictTransportSecurity = "max-age=31536000";
            }

            await next(context);
        });
    }
}
