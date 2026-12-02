using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace WoWCharacterTracker.Services.Streaming;

// The stream overlay as a web page for an OBS / Streamlabs Browser source: http://localhost:<port>/
// serves the page (Assets/overlay.html, inside the exe) and /state the current StreamSnapshot as
// JSON, which the page asks for every couple of seconds. Only localhost can reach it, unless
// "Allow from LAN" is on (a streaming PC running OBS next to the gaming PC): then it listens on every
// address. Windows only lets a normal user do that after a one-time URL reservation, which
// LanAccess.AllowAsync makes (with a firewall rule for the local network) after an admin OK.
sealed class OverlayServer : IDisposable
{
    readonly HttpListener listener = new();
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    static readonly Lazy<byte[]> Page = new(() =>
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Stream/overlay.html")!;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    });
    // The brand line's logo: the app's own icon (already in the exe as a WPF resource), empty if it can't be read.
    static readonly Lazy<byte[]> Logo = new(() =>
    {
        try
        {
            using var s = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
            if (s is null) return [];
            using var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UriFormatException) { return []; }
    });

    public StreamSnapshot Snapshot { get; set; } = StreamSnapshot.Empty;
    public string Url { get; }
    public bool Lan { get; }
    // Start failed because Windows hasn't reserved the LAN address for this user yet (LanAccess).
    public bool NeedsLanAccess { get; private set; }

    public OverlayServer(int port, bool lan = false)
    {
        Lan = lan;
        Url = $"http://localhost:{port}/";
        listener.Prefixes.Add(lan ? $"http://+:{port}/" : Url);
    }

    const int AccessDenied = 5;

    // False (with the reason logged) when the port is taken or Windows says no.
    public bool Start()
    {
        try
        {
            listener.Start();
        }
        catch (HttpListenerException ex) when (Lan && ex.ErrorCode == AccessDenied)
        {
            NeedsLanAccess = true;
            Log.Warn("The stream overlay can't listen on your network yet: Windows needs an admin OK once. Click Allow on this PC under Allow from LAN.");
            return false;
        }
        catch (HttpListenerException ex)
        {
            Log.Warn($"Couldn't start the stream overlay on {Url} ({ex.Message}). Another program may use that port.");
            return false;
        }
        _ = Task.Run(ServeAsync);
        return true;
    }

    string? lastProblem;

    async Task ServeAsync()
    {
        while (listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            try
            {
                Answer(ctx);
                lastProblem = null;
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException) { }
            catch (Exception ex) // anything else only fails this request, the overlay keeps serving
            {
                // The page asks every couple of seconds, so the same problem is said once until it's gone.
                var problem = $"{ctx.Request.Url?.AbsolutePath} ({ex.Message})";
                if (problem != lastProblem) Log.Warn($"The stream overlay couldn't answer {problem}.");
                lastProblem = problem;
                try { ctx.Response.Abort(); } catch (ObjectDisposedException) { }
            }
        }
    }

    void Answer(HttpListenerContext ctx)
    {
        var res = ctx.Response;
        res.Headers["Cache-Control"] = "no-store";
        var (body, type, status) = ctx.Request.Url?.AbsolutePath switch
        {
            "/" or "/index.html" => (Page.Value, "text/html; charset=utf-8", 200),
            "/logo.ico" when Logo.Value.Length > 0 => (Logo.Value, "image/x-icon", 200),
            "/state" => (JsonSerializer.SerializeToUtf8Bytes(Snapshot with { Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds() }, Json), "application/json", 200),
            _ => (Encoding.UTF8.GetBytes("Not found"), "text/plain", 404),
        };
        res.StatusCode = status;
        res.ContentType = type;
        res.ContentLength64 = body.Length;
        res.OutputStream.Write(body);
        res.Close();
    }

    public void Dispose()
    {
        try { listener.Stop(); listener.Close(); } catch (ObjectDisposedException) { }
    }
}
