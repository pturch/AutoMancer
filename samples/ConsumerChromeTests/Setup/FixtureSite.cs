// Copyright (c) AutoMancer Contributors. Licensed under the Apache License, Version 2.0.
using System.Net;
using System.Net.Sockets;

namespace ConsumerChromeTests;

// Serves the files in Site/ from localhost on a free port, so the tests need no network and Chrome treats the origin as a secure context.
internal sealed class FixtureSite : IDisposable
{
    // Where the build copies Site/ (see the .csproj).
    internal static readonly string SiteDir = Path.Combine(AppContext.BaseDirectory, "Site");

    private readonly HttpListener _listener = new();

    // The site's root address, e.g. http://localhost:51234/.
    internal string Url { get; }

    // Binds a free port and starts answering requests.
    internal FixtureSite()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        Url = $"http://localhost:{port}/";
        _listener.Prefixes.Add(Url);
        _listener.Start();
        _ = ServeAsync();
    }

    // Answers requests until the listener is stopped: "/" is index.html, any other path is that file from Site/, and a .txt file is sent as a download.
    private async Task ServeAsync()
    {
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            var response = context.Response;
            try
            {
                // GetFileName drops any directory part, so a request can't reach outside Site/.
                var name = Path.GetFileName(context.Request.Url!.AbsolutePath);
                var file = Path.Combine(SiteDir, name == "" ? "index.html" : name);

                if (!File.Exists(file))
                {
                    response.StatusCode = 404;
                }
                else if (Path.GetExtension(file) == ".txt")
                {
                    response.ContentType = "text/plain; charset=utf-8";
                    response.AddHeader("Content-Disposition", $"attachment; filename={Path.GetFileName(file)}");
                    await response.OutputStream.WriteAsync(await File.ReadAllBytesAsync(file));
                }
                else
                {
                    response.ContentType = "text/html; charset=utf-8";
                    await response.OutputStream.WriteAsync(await File.ReadAllBytesAsync(file));
                }
                response.Close();
            }
            // Chrome dropped this connection mid-response (a cancelled load or a reload); drop the response and keep serving the next request.
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                response.Abort();
            }
        }
    }

    // Stops serving.
    public void Dispose() => _listener.Close();
}
