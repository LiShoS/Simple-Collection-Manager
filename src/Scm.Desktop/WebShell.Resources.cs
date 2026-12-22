using System.IO;
using System.Reflection;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Scm.Core;

namespace Scm.Desktop;
public sealed partial class WebShell
{
    static Stream? Asset(string name) => Assembly.GetExecutingAssembly().GetManifestResourceStream("SCM.Web." + name);
    static string CustomFile => Path.Combine(App.DataDir, "custom.css");

    async void ResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var core = view.CoreWebView2;
        var deferral = e.GetDeferral();
        var requestToken = popupRequests?.Token ?? lifetime.Token;
        Stream? content = null;
        bool handedOff = false;
        try
        {
            string mime = "text/plain";
            int code = 404;
            if (Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "scm.local" && uri.IsDefaultPort && e.Request.Method == "GET")
            {
                var name = uri.AbsolutePath.TrimStart('/');
                if (Assets.TryGetValue(name, out var type))
                {
                    content = Asset(name);
                    mime = type;
                }
                else if (name == "custom.css")
                {
                    mime = "text/css; charset=utf-8";
                    content = new MemoryStream(File.Exists(CustomFile) && new FileInfo(CustomFile).Length <= 1024 * 1024 ? File.ReadAllBytes(CustomFile) : Array.Empty<byte>());
                }
                else if (name.StartsWith("reader/", StringComparison.Ordinal))
                {
                    var parts = name.Split('/');
                    var session = reader;
                    if (parts.Length == 4 && session != null && parts[1] == session.Id && int.TryParse(parts[2], out int pageIndex) && (parts[3] is "thumb" or "full"))
                    {
                        var page = await session.ReadAsync(pageIndex, parts[3] == "thumb", requestToken);
                        if (page.HasValue)
                        {
                            content = page.Value.Content;
                            mime = page.Value.Mime;
                        }
                    }
                }
                else if (name.StartsWith("media/", StringComparison.Ordinal))
                {
                    var parts = name.Split('/');
                    if ((parts.Length == 3 || parts.Length == 4 && parts[3] == "thumb") && records.TryGetValue(parts[1], out var work))
                    {
                        string path = parts[2] == "cover" ? work.Cover : int.TryParse(parts[2], out int i) && i >= 0 && i < work.Previews.Count ? work.Previews[i] : "";
                        if (!string.IsNullOrWhiteSpace(path))
                            (content, mime) = await ReadImageAsync(App.Pref.Root, path, parts[2] == "cover" ? 480 : parts.Length == 4 ? 240 : 0, requestToken);
                    }
                }
                else if (name == "field-media/" && uri.Query.StartsWith("?ref=", StringComparison.Ordinal))
                {
                    var fieldImage = Uri.UnescapeDataString(uri.Query.Substring(5));
                    if (ArtworkStore.IsManaged(fieldImage))
                        (content,mime) = await ReadImageAsync(App.Pref.Root,fieldImage,640,requestToken);
                }
                else if (name == "type-media/" && uri.Query.StartsWith("?name=", StringComparison.Ordinal))
                {
                    var icon = App.Pref.EditorProfile(Uri.UnescapeDataString(uri.Query.Substring(6))).Icon;
                    if (ArtworkStore.IsManaged(icon))
                        (content, mime) = await ReadImageAsync(App.Pref.Root, icon, 96, requestToken);
                }
                else if (name.StartsWith("party-media/", StringComparison.Ordinal))
                {
                    var parts = name.Split('/');
                    if (parts.Length == 3 && App.Pref.CustomLists.ContainsKey(parts[1]) && uri.Query.StartsWith("?name=", StringComparison.Ordinal))
                    {
                        var partyName = Uri.UnescapeDataString(uri.Query.Substring(6));
                        if (App.Pref.Profiles.TryGetValue(App.Pref.ExistingProfileKey(parts[1], partyName), out var profile))
                        {
                            string path = (parts[1], parts[2]) switch
                            {
                                ("Creator", "Portrait") => profile.Portrait,
                                (_, "Portrait") when !Preferences.IsParty(parts[1]) => profile.Portrait,
                                ("Developer" or "Circle", "SmallLogo") => profile.SmallLogo,
                                ("Developer" or "Circle", "FullLogo") => profile.FullLogo,
                                _ => ""
                            };
                            if (!string.IsNullOrWhiteSpace(path))
                                (content, mime) = await ReadImageAsync(App.Pref.Root, path, parts[2] == "SmallLogo" ? 96 : 1200, requestToken);
                        }
                    }
                }

                if (content != null)
                    code = 200;
            }

            requestToken.ThrowIfCancellationRequested();
            if (!closed)
            {
                e.Response = core.Environment.CreateWebResourceResponse(content ?? new MemoryStream(), code, code == 200 ? "OK" : "Not Found", "Content-Type: " + mime + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nContent-Security-Policy: default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'none'; object-src 'none'; frame-src 'none'; base-uri 'none'; form-action 'none'\r\n");
                handedOff = true;
            }
        }
        catch (Exception ex)
        {
            if (ex is not OperationCanceledException)
                DiagnosticLog.Write(App.DataDir, "Resource", ex);
            if (!closed)
                try
                {
                    e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(), 404, "Not Found", "Content-Type: text/plain");
                }
                catch
                {
                }
        }
        finally
        {
            if (!handedOff)
                content?.Dispose();
            try
            {
                deferral.Complete();
            }
            catch when (closed)
            {
            }
        }
    }

    static readonly object encodedLock = new();
    static readonly Dictionary<(string Path, int Size, long Stamp, long Length), (byte[] Data, long Used)> encoded = new();
    static long encodedBytes, encodedClock;
    const long EncodedLimit = 24L * 1024 * 1024;
    static readonly SemaphoreSlim encoders = new(2);
    static async Task<(Stream? Content, string Mime)> ReadImageAsync(string root, string path, int width, CancellationToken token)
    {
        var full = Paths.Resolve(root, path);
        var nativeMime = WebReaderSession.BrowserMime(full);
        var info = new FileInfo(full);
        var key = (full, width, info.LastWriteTimeUtc.Ticks, info.Exists ? info.Length : 0L);
        bool cacheable = width > 0 && width <= 480;
        if (cacheable)
            lock (encodedLock)
            {
                if (encoded.TryGetValue(key, out var hit))
                {
                    encoded[key] = (hit.Data, ++encodedClock);
                    return (new MemoryStream(hit.Data, false), "image/png");
                }
            }

        if (nativeMime != null && width == 0)
            return (await WebReaderSession.ReadBrowserFileAsync(full, token), nativeMime);
        var image = await NativeImageDecoder.LoadThumbnailAsync(root, path, width, token);
        if (image == null)
            return nativeMime != null ? (await WebReaderSession.ReadBrowserFileAsync(full, token), nativeMime) : (null, "text/plain");
        await encoders.WaitAsync(token);
        byte[] bytes;
        try
        {
            bytes = await Task.Run(() =>
            {
                using var ms = new MemoryStream();
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(ms);
                return ms.ToArray();
            }, token);
        }
        finally
        {
            encoders.Release();
        }

        if (cacheable && bytes.LongLength <= EncodedLimit / 4)
            lock (encodedLock)
            {
                if (encoded.Remove(key, out var old))
                    encodedBytes -= old.Data.LongLength;
                while (encoded.Count >= 256 || encodedBytes + bytes.LongLength > EncodedLimit)
                {
                    var oldest = encoded.MinBy(x => x.Value.Used);
                    encodedBytes -= oldest.Value.Data.LongLength;
                    encoded.Remove(oldest.Key);
                }

                encoded[key] = (bytes, ++encodedClock);
                encodedBytes += bytes.LongLength;
            }

        return (new MemoryStream(bytes, false), "image/png");
    }
}
