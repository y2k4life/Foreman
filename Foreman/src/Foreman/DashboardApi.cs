using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Mafi;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Serves the Foreman dashboard from the game's own web server at <c>/foreman</c>: the static export of
/// Foreman.Dashboard (<c>npm run export</c>), embedded in Foreman.dll at build time, one resource per file named
/// <c>dashboard/&lt;path&gt;</c>. Nothing is read from disk, so only what was built is served: a file dropped into the
/// mod folder is never served as Foreman's. The files are plain HTML,
/// JavaScript, CSS and fonts; all of it runs in the browser, which reads the Foreman routes from the same origin.
/// Served on the network thread (<see cref="WebRouteStage.Background"/>), so it never touches the game.
/// </summary>
/// <remarks>
/// Game routes match a fixed number of path segments and have no catch-all, so there is one route per folder depth,
/// each capture a parameter of the same name. The files are read once and kept in memory (about 5 MB).
/// </remarks>
public sealed class DashboardApi
{
    /// <summary>Where the dashboard is served.</summary>
    public const string BasePath = "/foreman";

    private const string ResourcePrefix = "dashboard/";
    private const string ImmutableCache = "public, max-age=31536000, immutable";
    private const string RevalidateCache = "no-cache";

    private static readonly Dictionary<string, string> s_contentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        // Next's page data for client navigation; in an export the router expects it as plain text.
        [".txt"] = "text/plain; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".woff2"] = "font/woff2",
        [".woff"] = "font/woff",
        [".ico"] = "image/x-icon",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".svg"] = "image/svg+xml",
        [".webp"] = "image/webp",
    };

    private readonly Dictionary<string, byte[]> _files;
    private readonly int _maxDepth;

    private DashboardApi(Dictionary<string, byte[]> files, int maxDepth)
    {
        _files = files;
        _maxDepth = maxDepth;
    }

    /// <summary>
    /// Reads the dashboard embedded in <paramref name="assembly"/>; null when there is none (a Debug build without the
    /// dashboard export), so the mod still serves its data routes.
    /// </summary>
    public static DashboardApi Load(Assembly assembly)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        int maxDepth = 0;
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            // MSBuild writes the folders of a resource's name with backslashes: served paths use slashes.
            string relative = resource.Substring(ResourcePrefix.Length).Replace('\\', '/');
            if (!s_contentTypes.ContainsKey(Extension(relative)))
            {
                continue;
            }

            using (Stream stream = assembly.GetManifestResourceStream(resource))
            {
                files[relative] = ReadAll(stream);
            }

            maxDepth = Math.Max(maxDepth, relative.Split('/').Length);
        }

        return files.Count == 0 ? null : new DashboardApi(files, maxDepth);
    }

    /// <summary>The bytes of an embedded resource.</summary>
    private static byte[] ReadAll(Stream stream)
    {
        var bytes = new byte[stream.Length];
        int read = 0;
        while (read < bytes.Length)
        {
            int n = stream.Read(bytes, read, bytes.Length - read);
            if (n == 0)
            {
                break;
            }

            read += n;
        }

        return bytes;
    }

    /// <summary>The extension of a served path, with its dot (<c>.html</c>); empty when it has none.</summary>
    private static string Extension(string path)
    {
        int dot = path.LastIndexOf('.');
        return dot > path.LastIndexOf('/') ? path.Substring(dot) : string.Empty;
    }

    /// <summary>Number of files served.</summary>
    public int FileCount => _files.Count;

    /// <summary>
    /// Registers <c>/foreman</c>, <c>/foreman.txt</c> and one route per folder depth below it; returns how many were
    /// added.
    /// </summary>
    public int Register(WebApiServer server)
    {
        const string description = "Foreman dashboard: open http://localhost:3073/foreman in a browser.";
        var handlers = new Delegate[]
        {
            new Func<string, WebRouteResponse>(a => Serve(a)),
            new Func<string, string, WebRouteResponse>((a, b) => Serve(a, b)),
            new Func<string, string, string, WebRouteResponse>((a, b, c) => Serve(a, b, c)),
            new Func<string, string, string, string, WebRouteResponse>((a, b, c, d) => Serve(a, b, c, d)),
            new Func<string, string, string, string, string, WebRouteResponse>((a, b, c, d, e) => Serve(a, b, c, d, e)),
        };
        string[] captures = { "{a}", "{b}", "{c}", "{d}", "{e}" };

        int added = server.RegisterRoute(BasePath, WebRouteStage.Background, new Func<WebRouteResponse>(() => Serve()), "GET", description) ? 1 : 0;

        // A link to the root page fetches its data at /foreman.txt, beside the folder rather than in it: without this
        // route the game answers 404 and Next reloads the whole page instead of switching to it.
        added += server.RegisterRoute(BasePath + ".txt", WebRouteStage.Background, new Func<WebRouteResponse>(() => Serve("index.txt")), "GET", description) ? 1 : 0;
        for (int depth = 1; depth <= Math.Min(_maxDepth, handlers.Length); depth++)
        {
            string path = BasePath + "/" + string.Join("/", captures, 0, depth);
            added += server.RegisterRoute(path, WebRouteStage.Background, handlers[depth - 1], "GET", description) ? 1 : 0;
        }

        if (_maxDepth > handlers.Length)
        {
            Log.Warning($"Foreman: dashboard files nested {_maxDepth} folders deep, only {handlers.Length} are served");
        }

        return added;
    }

    /// <summary>
    /// The file at the given path below <c>/foreman</c>. A page is asked for without its extension
    /// (<c>/foreman/power</c> is <c>power.html</c>); <c>/foreman</c> itself is <c>index.html</c>.
    /// </summary>
    private WebRouteResponse Serve(params string[] segments)
    {
        string path = string.Join("/", segments);
        if (TryGet(path.Length == 0 ? "index.html" : path, out string name, out byte[] data)
            || TryGet(path + ".html", out name, out data)
            || TryGet(path + "/index.html", out name, out data)
            || TryGet(SegmentFile(path), out name, out data))
        {
            // Files under _next/static have a content hash in their name, so the browser may keep them for good.
            string cache = name.StartsWith("_next/static/", StringComparison.Ordinal) ? ImmutableCache : RevalidateCache;
            return WebRouteResponse.Bytes(s_contentTypes[Extension(name)], data).WithHeader("Cache-Control", cache);
        }

        return TryGet("404.html", out _, out data)
            ? WebRouteResponse.Bytes(s_contentTypes[".html"], data, 404)
            : WebRouteResponse.NotFound($"No dashboard file '{path}'.");
    }

    /// <summary>
    /// Next asks for a page's prefetch data as <c>power/__next.power.__PAGE__.txt</c>, which the export writes as
    /// <c>power/__next.power/__PAGE__.txt</c>: the dots after the first segment name become folders.
    /// </summary>
    private static string SegmentFile(string path)
    {
        const string prefix = "__next.";
        const string suffix = ".txt";
        int slash = path.LastIndexOf('/');
        string file = path.Substring(slash + 1);
        if (!file.StartsWith(prefix, StringComparison.Ordinal) || !file.EndsWith(suffix, StringComparison.Ordinal))
        {
            return path;
        }

        string[] parts = file.Substring(prefix.Length, file.Length - prefix.Length - suffix.Length).Split('.');
        if (parts.Length < 2)
        {
            return path;
        }

        return path.Substring(0, slash + 1) + prefix + parts[0] + "/" + string.Join("/", parts, 1, parts.Length - 1) + suffix;
    }

    private bool TryGet(string path, out string name, out byte[] data)
    {
        name = path;
        return _files.TryGetValue(path, out data);
    }
}
