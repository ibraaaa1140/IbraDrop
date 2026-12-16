using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using IbraDrop.Models;

namespace IbraDrop.Services;

public static class NetworkHelper
{
    private static readonly string[] VirtualKeywords =
    [
        "vmware", "virtualbox", "vbox", "hyper-v", "vethernet", "wsl",
        "docker", "tap-", "tap ", "tun", "openvpn", "wireguard", "tailscale",
        "zerotier", "hamachi", "radmin", "loopback", "bluetooth", "npcap",
        "km-test", "teredo", "6to4", "isatap", "nordlynx", "protonvpn", "warp"
    ];

    public static List<NetworkAdapterOption> GetAvailableIPv4Adapters()
    {
        string? defaultRouteIp = GetPrimaryOutboundIPv4();
        var options = new List<NetworkAdapterOption>();

        foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up)
                continue;

            if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                continue;

            IPInterfaceProperties ipProps;
            try
            {
                ipProps = ni.GetIPProperties();
            }
            catch
            {
                continue;
            }

            bool hasGateway = ipProps.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork &&
                !IPAddress.IsLoopback(g.Address) &&
                !g.Address.Equals(IPAddress.Any));

            string combinedName = $"{ni.Name} {ni.Description}".ToLowerInvariant();
            bool isVirtual = VirtualKeywords.Any(k => combinedName.Contains(k, StringComparison.Ordinal));

            foreach (UnicastIPAddressInformation unicast in ipProps.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork)
                    continue;

                byte[] bytes = unicast.Address.GetAddressBytes();
                if (IPAddress.IsLoopback(unicast.Address))
                    continue;

                // Abaikan APIPA / link-local 169.254.x.x
                if (bytes[0] == 169 && bytes[1] == 254)
                    continue;

                string ip = unicast.Address.ToString();
                bool isDefaultRoute = string.Equals(ip, defaultRouteIp, StringComparison.Ordinal);

                int score = 0;
                if (isDefaultRoute && !isVirtual) score += 1000;
                if (hasGateway) score += 500;
                if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 300;
                else if (ni.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 200;

                // Hotspot Windows ("Local Area Connection* ...") tetap berguna jika tidak ada router
                if (combinedName.Contains("wi-fi direct", StringComparison.Ordinal) ||
                    combinedName.Contains("local area connection*", StringComparison.Ordinal))
                {
                    score += 120;
                }

                if (isVirtual) score -= 1000;

                // Prioritaskan subnet private LAN umum (192.168.x.x, 10.x.x.x, 172.16-31.x.x)
                if (IsPrivateLan(bytes)) score += 50;

                options.Add(new NetworkAdapterOption
                {
                    Name = ni.Name,
                    Description = ni.Description,
                    IpAddress = ip,
                    InterfaceType = ni.NetworkInterfaceType.ToString(),
                    IsVirtual = isVirtual,
                    HasGateway = hasGateway,
                    IsDefaultRoute = isDefaultRoute,
                    Score = score
                });
            }
        }

        return options
            .GroupBy(o => o.IpAddress)
            .Select(g => g.OrderByDescending(x => x.Score).First())
            .OrderByDescending(o => o.Score)
            .ThenBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool IsPrivateLan(byte[] bytes)
    {
        return bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }

    private static string? GetPrimaryOutboundIPv4()
    {
        string[] probeTargets = ["8.8.8.8", "192.168.1.1", "10.0.0.1"];
        foreach (string target in probeTargets)
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.Connect(target, 65530);
                if (socket.LocalEndPoint is IPEndPoint endPoint && !IPAddress.IsLoopback(endPoint.Address))
                {
                    return endPoint.Address.ToString();
                }
            }
            catch
            {
                // Coba target berikutnya bila tidak ada rute keluar
            }
        }
        return null;
    }

    public static bool IsPortAvailable(int port)
    {
        if (port is < 1024 or > 65535) return false;
        try
        {
            using var listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            listener.Stop();
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static int FindAvailablePort(int preferredPort = 8765)
    {
        for (int p = preferredPort; p < preferredPort + 100 && p <= 65535; p++)
        {
            if (IsPortAvailable(p)) return p;
        }
        for (int p = 8080; p <= 8200; p++)
        {
            if (IsPortAvailable(p)) return p;
        }
        return preferredPort;
    }
}
