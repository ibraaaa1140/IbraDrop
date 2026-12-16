using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using IbraDrop.Services;
using Xunit;

namespace IbraDrop.Tests;

public class ShareFlowTests : IAsyncLifetime
{
    private string _tempDir = string.Empty;
    private ShareHubService _hub = null!;
    private LocalWebServer _server = null!;
    private int _port;

    public async Task InitializeAsync()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "IbraDropTests_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_tempDir);

        _hub = new ShareHubService
        {
            ReceiveDirectory = Path.Combine(_tempDir, "Received"),
            HostDisplayName = "TestHost"
        };
        _server = new LocalWebServer(_hub);
        _port = NetworkHelper.FindAvailablePort(18765);
        await _server.StartAsync("127.0.0.1", _port);
    }

    public async Task DisposeAsync()
    {
        await _server.DisposeAsync();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, true);
        }
        catch { }
    }

    [Fact]
    public void NetworkHelper_FindsAvailablePort_AndAdapters()
    {
        int port = NetworkHelper.FindAvailablePort(19100);
        Assert.InRange(port, 1024, 65535);

        var adapters = NetworkHelper.GetAvailableIPv4Adapters();
        Assert.NotNull(adapters);
        foreach (var a in adapters)
        {
            Assert.True(IPAddress.TryParse(a.IpAddress, out var ip));
            Assert.False(IPAddress.IsLoopback(ip));
        }
    }

    [Fact]
    public void QrHelper_GeneratesValidPng()
    {
        byte[] png = QrHelper.GeneratePngBytes("http://192.168.1.10:8765", 8);
        Assert.True(png.Length > 100);
        // PNG signature: 89 50 4E 47
        Assert.Equal(0x89, png[0]);
        Assert.Equal(0x50, png[1]);
        Assert.Equal(0x4E, png[2]);
        Assert.Equal(0x47, png[3]);
    }

    [Fact]
    public async Task WebClient_HtmlContainsCopyrightAndTraktirLink()
    {
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };
        string html = await http.GetStringAsync("/");

        Assert.Contains("IbraDrop", html);
        Assert.Contains("Copyright &copy; 2026 by IbraDev", html);
        Assert.Contains("Traktir Developer", html);
        Assert.Contains("https://sociabuzz.com/ibraaaa1140", html);
    }

    [Fact]
    public async Task TwoWay_TextAndMultiClientWebSocket_Works()
    {
        using var ws1 = new ClientWebSocket();
        using var ws2 = new ClientWebSocket();
        await ws1.ConnectAsync(new Uri($"ws://127.0.0.1:{_port}/ws?name=HP_Satu"), CancellationToken.None);
        await ws2.ConnectAsync(new Uri($"ws://127.0.0.1:{_port}/ws?name=Laptop_Dua"), CancellationToken.None);

        // Baca init frame pada kedua client
        string init1 = await WaitForEventTypeAsync(ws1, "init");
        string init2 = await WaitForEventTypeAsync(ws2, "init");
        Assert.Contains("\"type\":\"init\"", init1);
        Assert.Contains("\"type\":\"init\"", init2);

        // Tunggu sebentar untuk memastikan 2 client terdaftar
        await Task.Delay(100);
        Assert.Equal(2, _hub.GetClientsSnapshot().Count);

        // 1. Host kirim teks -> kedua client menerima lewat WebSocket
        _hub.AddHostText("Halo dari Laptop Host");

        string msg1 = await WaitForEventTypeAsync(ws1, "item_added");
        string msg2 = await WaitForEventTypeAsync(ws2, "item_added");
        Assert.Contains("Halo dari Laptop Host", msg1);
        Assert.Contains("Halo dari Laptop Host", msg2);

        // 2. Client HP kirim teks lewat HTTP POST -> Host & client lain menerima
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };
        var body = new StringContent("{\"text\":\"Balasan dari HP\",\"deviceName\":\"HP_Satu\"}", Encoding.UTF8, "application/json");
        var res = await http.PostAsync("/api/text", body);
        res.EnsureSuccessStatusCode();

        string msgFromClientOnWs2 = await WaitForEventTypeAsync(ws2, "item_added");
        Assert.Contains("Balasan dari HP", msgFromClientOnWs2);
        Assert.Contains("HP_Satu", msgFromClientOnWs2);
        Assert.Contains(_hub.GetItemsSnapshot(), i => i.TextContent == "Balasan dari HP" && i.SenderName == "HP_Satu");

        await ws1.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
        await ws2.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
    }

    [Fact]
    public async Task TwoWay_FileUploadAndDownload_ByteExact()
    {
        // File dari host ke client
        string hostFile = Path.Combine(_tempDir, "host_sample.bin");
        byte[] hostBytes = Enumerable.Range(0, 128 * 1024).Select(i => (byte)(i % 251)).ToArray();
        await File.WriteAllBytesAsync(hostFile, hostBytes);

        var hostItem = _hub.AddHostFile(hostFile);
        Assert.NotNull(hostItem);

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };
        byte[] downloadedHostBytes = await http.GetByteArrayAsync($"/api/files/{hostItem!.Id}");
        Assert.Equal(hostBytes, downloadedHostBytes);

        // File dari client ke host (multipart upload)
        byte[] clientBytes = Enumerable.Range(0, 200 * 1024).Select(i => (byte)((i * 7) % 256)).ToArray();
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("HP Test"), "deviceName");
        var fileContent = new ByteArrayContent(clientBytes);
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse("application/octet-stream");
        form.Add(fileContent, "files", "foto_uji.bin");

        var uploadRes = await http.PostAsync("/api/upload", form);
        uploadRes.EnsureSuccessStatusCode();
        string json = await uploadRes.Content.ReadAsStringAsync();
        Assert.Contains("foto_uji.bin", json);

        string expectedSavedPath = Path.Combine(_hub.ReceiveDirectory, "foto_uji.bin");
        Assert.True(File.Exists(expectedSavedPath));
        Assert.Equal(clientBytes, await File.ReadAllBytesAsync(expectedSavedPath));
    }

    [Fact]
    public async Task PinProtection_BlocksUnauthorized_AndUnlocksWithPin()
    {
        _hub.RequirePin = true;
        _hub.PinCode = "4829";

        var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var http = new HttpClient(handler) { BaseAddress = new Uri($"http://127.0.0.1:{_port}") };

        // Tanpa PIN harus ditolak 401
        var unauthRes = await http.PostAsync("/api/text",
            new StringContent("{\"text\":\"tes\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthRes.StatusCode);

        // PIN salah ditolak
        var wrongPinRes = await http.PostAsync("/api/auth",
            new StringContent("{\"pin\":\"0000\"}", Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.Unauthorized, wrongPinRes.StatusCode);

        // PIN benar mendapat cookie dan bisa kirim teks
        var okPinRes = await http.PostAsync("/api/auth",
            new StringContent("{\"pin\":\"4829\"}", Encoding.UTF8, "application/json"));
        okPinRes.EnsureSuccessStatusCode();

        var authedRes = await http.PostAsync("/api/text",
            new StringContent("{\"text\":\"akses valid\"}", Encoding.UTF8, "application/json"));
        authedRes.EnsureSuccessStatusCode();

        Assert.Contains(_hub.GetItemsSnapshot(), x => x.TextContent == "akses valid");
    }

    private static async Task<string> ReceiveMessageAsync(ClientWebSocket ws)
    {
        var buffer = new byte[16384];
        using var ms = new MemoryStream();
        while (true)
        {
            var res = await ws.ReceiveAsync(buffer, CancellationToken.None);
            ms.Write(buffer, 0, res.Count);
            if (res.EndOfMessage) break;
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static async Task<string> WaitForEventTypeAsync(ClientWebSocket ws, string eventType)
    {
        for (int i = 0; i < 10; i++)
        {
            string msg = await ReceiveMessageAsync(ws);
            using var doc = JsonDocument.Parse(msg);
            if (doc.RootElement.TryGetProperty("type", out var t) && t.GetString() == eventType)
            {
                return msg;
            }
        }
        throw new TimeoutException($"Event {eventType} tidak diterima.");
    }
}
