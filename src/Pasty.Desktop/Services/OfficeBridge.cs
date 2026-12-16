using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using Pasty.Core.Context;
using Pasty.Core.Settings;
using Pasty.Core.Tips;

namespace Pasty.Desktop.Services;

/// <summary>
/// Listens on localhost for the Pasty add-in in Word, which reduces the document to a label inside Word
/// and sends just that label ("word.letter"). Runs only while the user has tips and the Word add-in
/// switched on, and stops when observing is paused, like every other source.
/// <list type="bullet">
/// <item>Loopback only (<c>http://localhost:29817/</c>, or the next port in <see cref="OfficeBridgePolicy.Ports"/>
/// if that one is taken); nothing on the network can reach it.</item>
/// <item>Requests must come from the add-in's own origin; Pasty answers the browser's private-network
/// preflight for that origin only.</item>
/// <item>Bodies over 1 KB are refused; only ids in <see cref="WordSignals.All"/> or <see cref="ExcelSignals.All"/> are accepted, and no text
/// from a request is ever shown, stored or logged.</item>
/// </list>
/// </summary>
internal sealed class OfficeBridge : IContextSource
{
    private const int MaxBody = OfficeBridgePolicy.MaxBody;

    private HttpListener? _listener;

    public string Id => "word-addin";

    public string Description => "Labels from the Pasty add-in in Word (like \"letter\" or \"long document\"), on this computer only. Never your document's text";

    public event Action<ContextSignal>? Signal;

    /// <summary>Why the bridge isn't listening (e.g. the port is taken), or null.</summary>
    public string? Problem { get; private set; }

    public bool IsConsented(PastySettings settings) => (TipEngine.EnabledGroups(settings) & TipGroup.Office) != 0;

    /// <summary>The port in use while listening, or null.</summary>
    public int? ActivePort { get; private set; }

    public void Start()
    {
        if (_listener is not null) return;
        var failures = new List<string>();
        foreach (var port in OfficeBridgePolicy.Ports)
        {
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://localhost:{port}/");
            try
            {
                listener.Start();
            }
            catch (HttpListenerException ex)
            {
                failures.Add($"{port}: {ex.Message}");
                listener.Close();
                continue;
            }
            Problem = null;
            ActivePort = port;
            _listener = listener;
            _ = Task.Run(() => ServeAsync(listener));
            return;
        }
        Problem = "Couldn't listen for the Word add-in: every port Pasty tries is taken by another program.";
        Program.LogInfo(Problem + " " + string.Join("; ", failures));
    }

    public void Stop()
    {
        var listener = _listener;
        _listener = null;
        ActivePort = null;
        if (listener is null) return;
        try { listener.Stop(); listener.Close(); }
        catch (ObjectDisposedException) { }
    }

    private async Task ServeAsync(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;   // stopped
            }

            try
            {
                var signal = Handle(context.Request, context.Response);
                if (signal is not null)
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (_listener == listener) Signal?.Invoke(new ContextSignal(ContextKind.Office, signal));
                    });
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException)
            {
                // The caller went away mid-request. Nothing to do.
            }
            finally
            {
                try { context.Response.Close(); } catch (Exception) { }
            }
        }
    }

    /// <summary>Answers one request. Returns the accepted signal id, or null.</summary>
    internal static string? Handle(HttpListenerRequest request, HttpListenerResponse response)
    {
        var (status, signal, headers) = OfficeBridgePolicy.Decide(request.HttpMethod, request.Url?.AbsolutePath ?? "", request.Headers["Origin"],
            request.ContentLength64, () => ReadBody(request));
        foreach (var (name, value) in headers) response.AddHeader(name, value);
        response.StatusCode = status;
        if (status == 200)
        {
            var bytes = Encoding.UTF8.GetBytes(OfficeBridgePolicy.PingBody);
            response.ContentType = "application/json";
            response.OutputStream.Write(bytes);
        }
        return signal;
    }

    private static string? ReadBody(HttpListenerRequest request)
    {
        var buffer = new char[MaxBody + 1];
        using var reader = new StreamReader(request.InputStream, request.ContentEncoding ?? Encoding.UTF8);
        var read = reader.ReadBlock(buffer, 0, buffer.Length);
        return read > MaxBody ? null : new string(buffer, 0, read);
    }

    public void Dispose() => Stop();
}
