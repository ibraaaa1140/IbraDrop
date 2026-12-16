using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using IbraDrop.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Microsoft.Net.Http.Headers;

namespace IbraDrop.Services;

public sealed class LocalWebServer : IAsyncDisposable
{
    private readonly ShareHubService _hub;
    private readonly ConcurrentDictionary<string, SocketClient> _sockets = new();
    private WebApplication? _app;
    private int _port;
    private string _activeIp = "127.0.0.1";
    private readonly string _htmlTemplate;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private sealed class SocketClient(WebSocket socket)
    {
        public WebSocket Socket { get; } = socket;
        public SemaphoreSlim SendLock { get; } = new(1, 1);
        public volatile bool IsClosed;
    }

    public bool IsRunning => _app != null;
    public int Port => _port;
    public string ActiveIp
    {
        get => _activeIp;
        set => _activeIp = value;
    }

    public string CurrentShareUrl => _hub.RequirePin
        ? $"http://{_activeIp}:{_port}/?pin={_hub.PinCode}"
        : $"http://{_activeIp}:{_port}";

    public string CurrentDisplayAddress => $"http://{_activeIp}:{_port}";

    public LocalWebServer(ShareHubService hub)
    {
        _hub = hub;
        _htmlTemplate = LoadEmbeddedHtml();

        _hub.ItemAdded += OnItemAdded;
        _hub.ItemRemoved += OnItemRemoved;
        _hub.ItemsCleared += OnItemsCleared;
        _hub.ClientsChanged += OnClientsChanged;
    }

    private static string LoadEmbeddedHtml()
    {
        var asm = Assembly.GetExecutingAssembly();
        string? resName = asm.GetManifestResourceNames()
            .FirstOrDefault(n => n.EndsWith("Web.index.html", StringComparison.OrdinalIgnoreCase));

        if (resName == null)
        {
            throw new InvalidOperationException("Embedded resource Web/index.html tidak ditemukan.");
        }

        using Stream stream = asm.GetManifestResourceStream(resName)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public async Task StartAsync(string activeIp, int port)
    {
        await StopAsync();

        _activeIp = activeIp;
        _port = port;

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            kestrel.Limits.MaxRequestBodySize = null; // Streaming file besar tanpa batas 30 MB
            kestrel.Limits.MinRequestBodyDataRate = null;
            kestrel.ListenAnyIP(port);
        });

        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(20)
        });

        ConfigureRoutes(app);

        await app.StartAsync();
        _app = app;
    }

    public async Task StopAsync()
    {
        foreach (var kv in _sockets)
        {
            try
            {
                if (kv.Value.Socket.State == WebSocketState.Open)
                {
                    await kv.Value.Socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Server stopped", CancellationToken.None);
                }
            }
            catch
            {
                // Abaikan saat shutdown
            }
            _hub.UnregisterClient(kv.Key);
        }
        _sockets.Clear();

        if (_app != null)
        {
            try
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }
            catch
            {
                // Abaikan error saat stop
            }
            _app = null;
        }
    }

    private void ConfigureRoutes(WebApplication app)
    {
        app.MapGet("/", (HttpContext ctx) =>
        {
            string? queryPin = ctx.Request.Query["pin"].FirstOrDefault();
            if (_hub.RequirePin && string.Equals(queryPin, _hub.PinCode, StringComparison.Ordinal))
            {
                ctx.Response.Cookies.Append("ibradrop_pin", _hub.PinCode, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax,
                    IsEssential = true
                });
            }

            ctx.Response.Headers.CacheControl = "no-store";
            return Results.Content(_htmlTemplate, "text/html; charset=utf-8");
        });

        app.MapGet("/api/info", (HttpContext ctx) =>
        {
            bool authed = IsAuthorized(ctx);
            return Results.Json(new
            {
                appName = "IbraDrop",
                hostName = _hub.HostDisplayName,
                address = CurrentDisplayAddress,
                pinRequired = _hub.RequirePin,
                authenticated = authed,
                clientIp = GetClientIp(ctx),
                connectedCount = _hub.GetClientsSnapshot().Count,
                items = authed ? _hub.GetItemDtosSnapshot() : Array.Empty<ShareItemDto>()
            }, JsonOpts);
        });

        app.MapPost("/api/auth", async (HttpContext ctx) =>
        {
            if (!_hub.RequirePin)
            {
                return Results.Json(new { ok = true }, JsonOpts);
            }

            PinRequest? body;
            try
            {
                body = await JsonSerializer.DeserializeAsync<PinRequest>(ctx.Request.Body, JsonOpts);
            }
            catch
            {
                return Results.BadRequest(new { ok = false, message = "Format data tidak valid." });
            }

            if (body != null && string.Equals(body.Pin?.Trim(), _hub.PinCode, StringComparison.Ordinal))
            {
                ctx.Response.Cookies.Append("ibradrop_pin", _hub.PinCode, new CookieOptions
                {
                    HttpOnly = true,
                    SameSite = Microsoft.AspNetCore.Http.SameSiteMode.Lax,
                    IsEssential = true
                });
                return Results.Json(new { ok = true }, JsonOpts);
            }

            return Results.Json(new { ok = false, message = "PIN salah. Cek PIN di layar laptop host." }, statusCode: 401);
        });

        app.MapGet("/api/qr.png", (HttpContext ctx) =>
        {
            if (_hub.RequirePin && !IsAuthorized(ctx) && !IsLoopback(ctx))
            {
                return Results.Unauthorized();
            }
            byte[] png = QrHelper.GeneratePngBytes(CurrentShareUrl, 8);
            return Results.File(png, "image/png");
        });

        app.MapPost("/api/text", async (HttpContext ctx) =>
        {
            if (!IsAuthorized(ctx))
            {
                return Results.Json(new { ok = false, message = "Masukkan PIN terlebih dahulu." }, statusCode: 401);
            }

            TextUploadRequest? req;
            try
            {
                req = await JsonSerializer.DeserializeAsync<TextUploadRequest>(ctx.Request.Body, JsonOpts);
            }
            catch
            {
                return Results.BadRequest(new { ok = false, message = "Payload JSON tidak valid." });
            }

            string text = req?.Text ?? string.Empty;
            if (string.IsNullOrWhiteSpace(text))
            {
                return Results.BadRequest(new { ok = false, message = "Teks tidak boleh kosong." });
            }

            if (text.Length > 500_000)
            {
                return Results.BadRequest(new { ok = false, message = "Teks terlalu panjang (maksimal 500.000 karakter)." });
            }

            string senderIp = GetClientIp(ctx);
            string senderName = !string.IsNullOrWhiteSpace(req?.DeviceName)
                ? req!.DeviceName!.Trim()
                : DetectDefaultDeviceName(ctx.Request.Headers.UserAgent.ToString(), senderIp);

            ShareItem added = _hub.AddClientText(text, senderName, senderIp);
            return Results.Json(new { ok = true, item = ShareItemDto.FromModel(added) }, JsonOpts);
        });

        app.MapPost("/api/upload", async (HttpContext ctx) =>
        {
            if (!IsAuthorized(ctx))
            {
                return Results.Json(new { ok = false, message = "Masukkan PIN terlebih dahulu." }, statusCode: 401);
            }

            if (string.IsNullOrWhiteSpace(ctx.Request.ContentType) ||
                !ctx.Request.ContentType.Contains("multipart/form-data", StringComparison.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { ok = false, message = "Harus mengirim multipart/form-data." });
            }

            var mediaType = MediaTypeHeaderValue.Parse(ctx.Request.ContentType);
            string? boundary = HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value;
            if (string.IsNullOrWhiteSpace(boundary))
            {
                return Results.BadRequest(new { ok = false, message = "Boundary multipart tidak ditemukan." });
            }

            string senderIp = GetClientIp(ctx);
            string headerDeviceName = Uri.UnescapeDataString(ctx.Request.Headers["X-Device-Name"].FirstOrDefault() ?? string.Empty);
            string senderName = !string.IsNullOrWhiteSpace(headerDeviceName)
                ? headerDeviceName.Trim()
                : DetectDefaultDeviceName(ctx.Request.Headers.UserAgent.ToString(), senderIp);

            var reader = new MultipartReader(boundary, ctx.Request.Body);
            var uploadedDtos = new List<ShareItemDto>();

            try
            {
                MultipartSection? section;
                while ((section = await reader.ReadNextSectionAsync(ctx.RequestAborted)) != null)
                {
                    if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var cd))
                        continue;

                    if (cd.IsFileDisposition())
                    {
                        string rawFileName = HeaderUtilities.RemoveQuotes(cd.FileNameStar).Value
                            ?? HeaderUtilities.RemoveQuotes(cd.FileName).Value
                            ?? $"file_{DateTime.Now:yyyyMMdd_HHmmss}";

                        string savePath = _hub.GetUniqueReceiveFilePath(rawFileName);
                        string displayFileName = Path.GetFileName(savePath);
                        long writtenBytes = 0;

                        try
                        {
                            await using (var fs = new FileStream(savePath, FileMode.Create, FileAccess.Write, FileShare.None, 65536, useAsync: true))
                            {
                                await section.Body.CopyToAsync(fs, 65536, ctx.RequestAborted);
                                writtenBytes = fs.Length;
                            }

                            var added = _hub.AddClientFile(displayFileName, savePath, writtenBytes, senderName, senderIp);
                            uploadedDtos.Add(ShareItemDto.FromModel(added));
                        }
                        catch
                        {
                            try { if (File.Exists(savePath)) File.Delete(savePath); } catch { }
                            throw;
                        }
                    }
                    else if (cd.IsFormDisposition())
                    {
                        string? fieldName = HeaderUtilities.RemoveQuotes(cd.Name).Value;
                        if (string.Equals(fieldName, "deviceName", StringComparison.OrdinalIgnoreCase))
                        {
                            using var sr = new StreamReader(section.Body, Encoding.UTF8);
                            string val = await sr.ReadToEndAsync(ctx.RequestAborted);
                            if (!string.IsNullOrWhiteSpace(val))
                            {
                                senderName = val.Trim()[..Math.Min(val.Trim().Length, 40)];
                            }
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                return Results.StatusCode(499);
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, message = $"Gagal mengunggah file: {ex.Message}" });
            }

            if (uploadedDtos.Count == 0)
            {
                return Results.BadRequest(new { ok = false, message = "Tidak ada file yang diterima." });
            }

            return Results.Json(new { ok = true, count = uploadedDtos.Count, items = uploadedDtos }, JsonOpts);
        });

        app.MapGet("/api/files/{id}", (string id, HttpContext ctx) =>
        {
            if (!IsAuthorized(ctx))
            {
                return Results.Unauthorized();
            }

            var item = _hub.FindItem(id);
            if (item == null || !item.IsFile || string.IsNullOrEmpty(item.FilePath) || !File.Exists(item.FilePath))
            {
                return Results.NotFound(new { ok = false, message = "File tidak ditemukan atau sudah dihapus." });
            }

            return Results.File(
                item.FilePath,
                item.ContentType,
                item.FileName,
                enableRangeProcessing: true);
        });

        app.Map("/ws", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            if (!IsAuthorized(ctx))
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            using WebSocket ws = await ctx.WebSockets.AcceptWebSocketAsync();
            string connId = Guid.NewGuid().ToString("N")[..12];
            string clientIp = GetClientIp(ctx);
            string ua = ctx.Request.Headers.UserAgent.ToString();
            string? customName = ctx.Request.Query["name"].FirstOrDefault();

            var socketClient = new SocketClient(ws);
            await socketClient.SendLock.WaitAsync(ctx.RequestAborted);
            try
            {
                _sockets[connId] = socketClient;
                _hub.RegisterClient(connId, clientIp, ua, customName);

                string initJson = JsonSerializer.Serialize(new
                {
                    type = "init",
                    items = _hub.GetItemDtosSnapshot(),
                    connectedCount = _hub.GetClientsSnapshot().Count
                }, JsonOpts);
                byte[] initBytes = Encoding.UTF8.GetBytes(initJson);
                await ws.SendAsync(initBytes, WebSocketMessageType.Text, true, ctx.RequestAborted);
            }
            finally
            {
                socketClient.SendLock.Release();
            }

            try
            {
                var buffer = new byte[4096];
                while (ws.State == WebSocketState.Open)
                {
                    var result = await ws.ReceiveAsync(buffer, ctx.RequestAborted);
                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        socketClient.IsClosed = true;
                        _sockets.TryRemove(connId, out _);
                        await socketClient.SendLock.WaitAsync();
                        try
                        {
                            if (ws.State == WebSocketState.CloseReceived || ws.State == WebSocketState.Open)
                            {
                                await ws.CloseOutputAsync(
                                    result.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                                    result.CloseStatusDescription ?? string.Empty,
                                    CancellationToken.None);
                            }
                        }
                        finally
                        {
                            socketClient.SendLock.Release();
                        }
                        break;
                    }

                    if (result.MessageType == WebSocketMessageType.Text && result.Count > 0)
                    {
                        string msg = Encoding.UTF8.GetString(buffer, 0, result.Count);
                        HandleClientSocketMessage(connId, msg);
                    }
                }
            }
            catch
            {
                // Koneksi terputus dari client
            }
            finally
            {
                socketClient.IsClosed = true;
                _sockets.TryRemove(connId, out _);
                _hub.UnregisterClient(connId);
            }
        });
    }

    private void HandleClientSocketMessage(string connId, string rawJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            if (!doc.RootElement.TryGetProperty("type", out var typeProp)) return;

            string? type = typeProp.GetString();
            if (type == "rename" && doc.RootElement.TryGetProperty("name", out var nameProp))
            {
                _hub.UpdateClientName(connId, nameProp.GetString() ?? string.Empty);
            }
        }
        catch
        {
            // Abaikan pesan socket yang tidak valid
        }
    }

    private bool IsAuthorized(HttpContext ctx)
    {
        if (!_hub.RequirePin) return true;

        if (ctx.Request.Cookies.TryGetValue("ibradrop_pin", out var cookiePin) &&
            string.Equals(cookiePin, _hub.PinCode, StringComparison.Ordinal))
            return true;

        string? headerPin = ctx.Request.Headers["X-IbraDrop-Pin"].FirstOrDefault();
        if (string.Equals(headerPin, _hub.PinCode, StringComparison.Ordinal))
            return true;

        string? queryPin = ctx.Request.Query["pin"].FirstOrDefault();
        if (string.Equals(queryPin, _hub.PinCode, StringComparison.Ordinal))
            return true;

        return false;
    }

    private static bool IsLoopback(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        return ip != null && IPAddress.IsLoopback(ip);
    }

    private static string GetClientIp(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        if (ip == null) return "Unknown";
        if (ip.IsIPv4MappedToIPv6) return ip.MapToIPv4().ToString();
        return ip.ToString();
    }

    private static string DetectDefaultDeviceName(string ua, string ip)
    {
        string lower = ua.ToLowerInvariant();
        if (lower.Contains("iphone")) return $"iPhone ({ip})";
        if (lower.Contains("ipad")) return $"iPad ({ip})";
        if (lower.Contains("android")) return $"HP Android ({ip})";
        if (lower.Contains("windows")) return $"Laptop Windows ({ip})";
        if (lower.Contains("macintosh") || lower.Contains("mac os")) return $"Mac ({ip})";
        return $"Perangkat ({ip})";
    }

    private void OnItemAdded(ShareItem item) => Broadcast(new { type = "item_added", item = ShareItemDto.FromModel(item) });
    private void OnItemRemoved(string id) => Broadcast(new { type = "item_removed", id });
    private void OnItemsCleared() => Broadcast(new { type = "cleared" });
    private void OnClientsChanged(IReadOnlyList<ConnectedClientInfo> clients) =>
        Broadcast(new { type = "clients_updated", connectedCount = clients.Count });

    private void Broadcast(object payload)
    {
        if (_sockets.IsEmpty) return;

        string json = JsonSerializer.Serialize(payload, JsonOpts);
        byte[] bytes = Encoding.UTF8.GetBytes(json);

        foreach (var kv in _sockets)
        {
            _ = SendBytesSafeAsync(kv.Key, kv.Value, bytes);
        }
    }

    private static async Task SendBytesSafeAsync(string _, SocketClient client, byte[] bytes)
    {
        if (client.IsClosed || client.Socket.State != WebSocketState.Open) return;
        await client.SendLock.WaitAsync();
        try
        {
            if (!client.IsClosed && client.Socket.State == WebSocketState.Open)
            {
                await client.Socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
            }
        }
        catch
        {
            // Socket terputus saat broadcast
        }
        finally
        {
            client.SendLock.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _hub.ItemAdded -= OnItemAdded;
        _hub.ItemRemoved -= OnItemRemoved;
        _hub.ItemsCleared -= OnItemsCleared;
        _hub.ClientsChanged -= OnClientsChanged;

        await StopAsync();
    }

    private sealed class PinRequest
    {
        public string? Pin { get; set; }
    }

    private sealed class TextUploadRequest
    {
        public string? Text { get; set; }
        public string? DeviceName { get; set; }
    }
}
