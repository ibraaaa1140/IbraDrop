using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using IbraDrop.Models;

namespace IbraDrop.Services;

public sealed class ShareHubService
{
    private readonly object _itemsLock = new();
    private readonly List<ShareItem> _items = [];
    private readonly ConcurrentDictionary<string, ConnectedClientInfo> _clients = new();

    public string ReceiveDirectory { get; set; }
    public string HostDisplayName { get; set; } = Environment.MachineName;

    public bool RequirePin { get; set; }
    public string PinCode { get; set; } = GenerateRandomPin();

    public event Action<ShareItem>? ItemAdded;
    public event Action<string>? ItemRemoved;
    public event Action? ItemsCleared;
    public event Action<IReadOnlyList<ConnectedClientInfo>>? ClientsChanged;

    public ShareHubService()
    {
        string downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "Downloads",
            "IbraDrop");
        Directory.CreateDirectory(downloads);
        ReceiveDirectory = downloads;
    }

    public static string GenerateRandomPin()
    {
        return Random.Shared.Next(1000, 9999).ToString();
    }

    public IReadOnlyList<ShareItem> GetItemsSnapshot()
    {
        lock (_itemsLock)
        {
            return _items.ToList();
        }
    }

    public IReadOnlyList<ShareItemDto> GetItemDtosSnapshot()
    {
        lock (_itemsLock)
        {
            return _items.Select(ShareItemDto.FromModel).ToList();
        }
    }

    public ShareItem? FindItem(string id)
    {
        lock (_itemsLock)
        {
            return _items.FirstOrDefault(x => x.Id == id);
        }
    }

    public ShareItem AddHostText(string text)
    {
        var item = new ShareItem
        {
            Kind = ShareItemKind.Text,
            Direction = ShareDirection.FromHost,
            SenderName = HostDisplayName,
            SenderIp = "Host",
            TextContent = text,
            CreatedAt = DateTime.Now
        };
        AddItemInternal(item);
        return item;
    }

    public ShareItem? AddHostFile(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        var info = new FileInfo(filePath);
        var item = new ShareItem
        {
            Kind = ShareItemKind.File,
            Direction = ShareDirection.FromHost,
            SenderName = HostDisplayName,
            SenderIp = "Host",
            FileName = info.Name,
            FilePath = info.FullName,
            FileSize = info.Length,
            ContentType = GuessContentType(info.Extension),
            CreatedAt = DateTime.Now
        };
        AddItemInternal(item);
        return item;
    }

    public ShareItem AddClientText(string text, string senderName, string senderIp)
    {
        var item = new ShareItem
        {
            Kind = ShareItemKind.Text,
            Direction = ShareDirection.FromClient,
            SenderName = string.IsNullOrWhiteSpace(senderName) ? $"Perangkat ({senderIp})" : senderName.Trim(),
            SenderIp = senderIp,
            TextContent = text,
            CreatedAt = DateTime.Now
        };
        AddItemInternal(item);
        return item;
    }

    public ShareItem AddClientFile(string originalFileName, string savedFilePath, long fileSize, string senderName, string senderIp)
    {
        var item = new ShareItem
        {
            Kind = ShareItemKind.File,
            Direction = ShareDirection.FromClient,
            SenderName = string.IsNullOrWhiteSpace(senderName) ? $"Perangkat ({senderIp})" : senderName.Trim(),
            SenderIp = senderIp,
            FileName = originalFileName,
            FilePath = savedFilePath,
            FileSize = fileSize,
            ContentType = GuessContentType(Path.GetExtension(originalFileName)),
            CreatedAt = DateTime.Now
        };
        AddItemInternal(item);
        return item;
    }

    private void AddItemInternal(ShareItem item)
    {
        lock (_itemsLock)
        {
            _items.Insert(0, item);
            if (_items.Count > 200)
            {
                _items.RemoveRange(200, _items.Count - 200);
            }
        }
        ItemAdded?.Invoke(item);
    }

    public bool RemoveItem(string id)
    {
        bool removed;
        lock (_itemsLock)
        {
            removed = _items.RemoveAll(x => x.Id == id) > 0;
        }
        if (removed)
        {
            ItemRemoved?.Invoke(id);
        }
        return removed;
    }

    public void ClearItems()
    {
        lock (_itemsLock)
        {
            _items.Clear();
        }
        ItemsCleared?.Invoke();
    }

    public string GetUniqueReceiveFilePath(string rawFileName)
    {
        Directory.CreateDirectory(ReceiveDirectory);

        string cleanName = Path.GetFileName(rawFileName);
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            cleanName = $"file_{DateTime.Now:yyyyMMdd_HHmmss}";
        }

        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            cleanName = cleanName.Replace(invalid, '_');
        }

        string baseName = Path.GetFileNameWithoutExtension(cleanName);
        string ext = Path.GetExtension(cleanName);
        string candidate = Path.Combine(ReceiveDirectory, cleanName);

        int counter = 1;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(ReceiveDirectory, $"{baseName} ({counter}){ext}");
            counter++;
        }

        return candidate;
    }

    public ConnectedClientInfo RegisterClient(string connectionId, string ipAddress, string userAgent, string? customName)
    {
        string platform = SummarizeUserAgent(userAgent);
        string deviceName = !string.IsNullOrWhiteSpace(customName)
            ? customName.Trim()
            : platform;

        var client = new ConnectedClientInfo
        {
            ConnectionId = connectionId,
            IpAddress = ipAddress,
            Platform = platform,
            DeviceName = deviceName,
            ConnectedAt = DateTime.Now
        };

        _clients[connectionId] = client;
        NotifyClientsChanged();
        return client;
    }

    public void UpdateClientName(string connectionId, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName)) return;
        if (_clients.TryGetValue(connectionId, out var client))
        {
            client.DeviceName = newName.Trim()[..Math.Min(newName.Trim().Length, 40)];
            NotifyClientsChanged();
        }
    }

    public void UnregisterClient(string connectionId)
    {
        if (_clients.TryRemove(connectionId, out _))
        {
            NotifyClientsChanged();
        }
    }

    public IReadOnlyList<ConnectedClientInfo> GetClientsSnapshot()
    {
        return _clients.Values.OrderBy(c => c.ConnectedAt).ToList();
    }

    private void NotifyClientsChanged()
    {
        ClientsChanged?.Invoke(GetClientsSnapshot());
    }

    private static string SummarizeUserAgent(string ua)
    {
        if (string.IsNullOrWhiteSpace(ua)) return "Perangkat";
        string lower = ua.ToLowerInvariant();
        if (lower.Contains("iphone")) return "iPhone";
        if (lower.Contains("ipad")) return "iPad";
        if (lower.Contains("android")) return "HP Android";
        if (lower.Contains("windows")) return "Laptop Windows";
        if (lower.Contains("macintosh") || lower.Contains("mac os")) return "Mac";
        if (lower.Contains("linux")) return "Linux";
        return "Browser";
    }

    private static string GuessContentType(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".svg" => "image/svg+xml",
            ".pdf" => "application/pdf",
            ".txt" or ".log" or ".md" => "text/plain",
            ".json" => "application/json",
            ".mp4" => "video/mp4",
            ".webm" => "video/webm",
            ".mp3" => "audio/mpeg",
            ".wav" => "audio/wav",
            ".zip" => "application/zip",
            ".apk" => "application/vnd.android.package-archive",
            _ => "application/octet-stream"
        };
    }
}
