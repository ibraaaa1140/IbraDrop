using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace IbraDrop.Services;

public static class FirewallHelper
{
    public const string RuleName = "IbraDrop LAN Share";

    public static async Task<bool> IsRuleConfiguredAsync()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "netsh",
                Arguments = $"advfirewall firewall show rule name=\"{RuleName}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc == null) return false;
            string output = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();
            return proc.ExitCode == 0 && output.Contains(RuleName, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool TryAllowAppAndPortElevated(string exePath, int port, out string message)
    {
        try
        {
            string cmd =
                $"netsh advfirewall firewall delete rule name=\"{RuleName}\" >nul 2>&1 & " +
                $"netsh advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow program=\"{exePath}\" enable=yes profile=private,public protocol=TCP & " +
                $"netsh advfirewall firewall add rule name=\"{RuleName} (Port {port})\" dir=in action=allow localport={port} protocol=TCP enable=yes profile=private,public";

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c {cmd}",
                Verb = "runas",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            proc?.WaitForExit(15000);

            if (proc is { ExitCode: 0 })
            {
                message = $"Aturan Windows Firewall berhasil ditambahkan untuk IbraDrop (Port {port}).";
                return true;
            }

            message = "Izin administrator dibatalkan atau gagal menerapkan aturan Firewall.";
            return false;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            message = "Permintaan izin Administrator (UAC) dibatalkan oleh pengguna.";
            return false;
        }
        catch (Exception ex)
        {
            message = $"Gagal mengatur Firewall: {ex.Message}";
            return false;
        }
    }
}
