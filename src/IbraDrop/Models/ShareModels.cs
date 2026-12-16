using System;
using System.IO;

namespace IbraDrop.Models;

public enum ShareItemKind
{
    Text,
    File
}

public enum ShareDirection
{
    FromHost,
    FromClient
}

public sealed class NetworkAdapterOption
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string IpAddress { get; init; } = string.Empty;
    public string InterfaceType { get; init; } = string.Empty;
    public bool IsVirtual { get; init; }
    public bool HasGateway { get; init; }
    public bool IsDefaultRoute { get; init; }
    public int Score { get; init; }

    public string DisplayLabel => IsVirtual
        ? $"{IpAddress} • {Name} (Virtual)"
        : $"{IpAddress} • {Name}";

    public override string ToString() => DisplayLabel;
}

public sealed class ShareItem
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];
    public ShareItemKind Kind { get; init; }
    public ShareDirection Direction { get; init; }
    public string SenderName { get; init; } = string.Empty;
    public string SenderIp { get; init; } = string.Empty;
    public DateTime CreatedAt { get; init; } = DateTime.Now;
    public string? TextContent { get; init; }
    public string? FileName { get; init; }
    public string? FilePath { get; init; }
    public long FileSize { get; init; }
    public string ContentType { get; init; } = "application/octet-stream";

    public bool IsText => Kind == ShareItemKind.Text;
    public bool IsFile => Kind == ShareItemKind.File;
    public bool IsFromHost => Direction == ShareDirection.FromHost;
    public bool FileExists => IsFile && !string.IsNullOrEmpty(FilePath) && File.Exists(FilePath);

    public string FormattedSize => FormatBytes(FileSize);
    public string FormattedTime => CreatedAt.ToString("HH:mm:ss");

    public string DirectionLabel => Direction == ShareDirection.FromHost
        ? "Dari Laptop ini"
        : $"Dari {SenderName}";

    public static string FormatBytes(long bytes)
    {
        if (bytes < 0) return "0 B";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        int unitIndex = 0;
        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }
        return unitIndex == 0 ? $"{bytes} B" : $"{value:0.##} {units[unitIndex]}";
    }
}

public sealed class ShareItemDto
{
    public string Id { get; init; } = string.Empty;
    public string Kind { get; init; } = string.Empty;
    public string Direction { get; init; } = string.Empty;
    public string SenderName { get; init; } = string.Empty;
    public string SenderIp { get; init; } = string.Empty;
    public string CreatedAtIso { get; init; } = string.Empty;
    public string FormattedTime { get; init; } = string.Empty;
    public string? TextContent { get; init; }
    public string? FileName { get; init; }
    public long FileSize { get; init; }
    public string FormattedSize { get; init; } = string.Empty;
    public string DownloadUrl { get; init; } = string.Empty;

    public static ShareItemDto FromModel(ShareItem item) => new()
    {
        Id = item.Id,
        Kind = item.Kind == ShareItemKind.Text ? "text" : "file",
        Direction = item.Direction == ShareDirection.FromHost ? "host" : "client",
        SenderName = item.SenderName,
        SenderIp = item.SenderIp,
        CreatedAtIso = item.CreatedAt.ToString("O"),
        FormattedTime = item.FormattedTime,
        TextContent = item.TextContent,
        FileName = item.FileName,
        FileSize = item.FileSize,
        FormattedSize = item.FormattedSize,
        DownloadUrl = item.IsFile ? $"/api/files/{item.Id}" : string.Empty
    };
}

public sealed class ConnectedClientInfo
{
    public string ConnectionId { get; init; } = string.Empty;
    public string DeviceName { get; set; } = string.Empty;
    public string IpAddress { get; init; } = string.Empty;
    public string Platform { get; init; } = "Browser";
    public DateTime ConnectedAt { get; init; } = DateTime.Now;

    public string DisplayText => $"{DeviceName} ({IpAddress})";
}
