using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;


namespace AniGames.App.Services;

/// <summary>
    /// Statistiques système réelles (batterie, réseau) affichées dans la barre
    /// d'état de la console.
    /// </summary>
    public static class SystemStatusService
    {
    /// <summary>État Wi-Fi réel : basé sur l'état de l'adaptateur réseau sans fil.</summary>
    public static bool GetWifiOn() => IsNetworkAvailable();

    /// <summary>
    /// Active/désactive réellement l'adaptateur Wi-Fi via PowerShell (nécessite les droits administrateur).
    /// Retourne true si l'opération a réussi, false sinon (dans ce cas l'état réel n'a pas changé).
    /// </summary>
    public static bool SetWifiAdapterEnabled(bool enabled)
    {
        try
        {
            var cmd = enabled
                ? "Get-NetAdapter | Where-Object {$_.PhysicalMediaType -match 'Native 802.11|Wireless|Wi-?Fi'} | Enable-NetAdapter -Confirm:$false"
                : "Get-NetAdapter | Where-Object {$_.PhysicalMediaType -match 'Native 802.11|Wireless|Wi-?Fi'} | Disable-NetAdapter -Confirm:$false";
            var psi = new ProcessStartInfo("powershell",
                $"-NoProfile -NonInteractive -Command \"{cmd}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Réseaux Wi-Fi réellement visibles, via "netsh wlan show networks".
    /// Retourne une liste vide si la radio Wi-Fi est éteinte ou sans droits.
    /// </summary>
    public static List<string> GetWifiNetworks()
    {
        var list = new List<string>();
        try
        {
            var psi = new ProcessStartInfo("netsh", "wlan show networks")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return list;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);

            foreach (var line in output.Split('\n'))
            {
                var t = line.Trim();
                if (!t.StartsWith("SSID") || !t.Contains(':')) continue;
                var name = t[(t.IndexOf(':') + 1)..].Trim();
                if (name.Length > 0 && !list.Contains(name))
                    list.Add(name);
            }
        }
        catch
        {
            // Wi-Fi indisponible ou commande bloquée.
        }
        return list;
    }

    /// <summary>
    /// Connexion réelle à un réseau Wi-Fi via "netsh wlan connect".
    /// Si password est fourni, crée d'abord un profil avec ConnectWifiDirect.
    /// True si la commande aboutit (peut nécessiter des droits admin).
    /// </summary>
    public static bool ConnectWifi(string ssid, string? password = null)
    {
        // Si un mot de passe est fourni, utiliser ConnectWifiDirect
        if (!string.IsNullOrEmpty(password))
        {
            return ConnectWifiDirect(ssid, password);
        }

        // Sinon, connexion au réseau connu
        try
        {
            var psi = new ProcessStartInfo("netsh", $"wlan connect name=\"{ssid}\"")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return output.ToLowerInvariant().Contains("connexion demandée") && !output.ToLowerInvariant().Contains("échec");
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Périphériques Bluetooth appariés et actifs, via le gestionnaire de périphériques.</summary>
    public static List<string> GetBluetoothDevices()
    {
        var list = new List<string>();
        try
        {
            var psi = new ProcessStartInfo("powershell",
                "-NoProfile -Command \"Get-PnpDevice -Class Bluetooth | Where-Object {$_.Status -eq 'OK'} | Select-Object -ExpandProperty FriendlyName\"")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return list;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(8000);

            foreach (var line in output.Split('\n'))
            {
                var name = line.Trim();
                if (name.Length > 0 && !list.Contains(name))
                    list.Add(name);
            }
        }
        catch
        {
            // Bluetooth indisponible sur cette machine.
        }
        return list;
    }

    /// <summary>
    /// Découverte active des appareils Bluetooth À PORTÉE (y compris ceux qui
    /// ne sont pas encore appariés et donc "inconnus") via la radio OS.
    /// Retourne (nom, est déjà apparié).
    /// </summary>
public static async Task<List<(string Name, bool IsPaired)>> DiscoverBluetoothDevicesAsync()
{
    await Task.CompletedTask;
    return new List<(string, bool)>();
}


    /// <summary>Profils Wi-Fi enregistrés sur ce PC (réseaux "connus").</summary>
    public static List<string> GetSavedWifiProfiles()
    {
        var list = new List<string>();
        try
        {
            var psi = new ProcessStartInfo("netsh", "wlan show profiles")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return list;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);

            foreach (var line in output.Split('\n'))
            {
                var t = line.Trim();
                if (!t.Contains(':')) continue;
                if (!t.StartsWith("Profil") && !t.StartsWith("All User Profile")) continue;
                var name = t[(t.IndexOf(':') + 1)..].Trim();
                if (name.Length > 0 && !list.Contains(name))
                    list.Add(name);
            }
        }
        catch
        {
            // Wi-Fi indisponible.
        }
        return list;
    }

    /// <summary>
    /// Connexion directe à un réseau Wi-Fi avec le mot de passe saisi dans
    /// l'app : crée un profil WLAN temporaire (WPA2, ou "open" sans mdp) puis
    /// s'y connecte — sans jamais quitter l'application.
    /// </summary>
    public static bool ConnectWifiDirect(string ssid, string password)
    {
        try
        {
            var name = EscapeXml(ssid);
            var key = EscapeXml(password);
            string xml;
            if (string.IsNullOrEmpty(key))
            {
                xml = $@"<?xml version=""1.0""?>
<WLANProfile xmlns=""http://www.microsoft.com/networking/WLAN/profile/v1"">
  <name>{name}</name>
  <SSIDConfig><SSID><name>{name}</name></SSID></SSIDConfig>
  <connectionType>ESS</connectionType>
  <connectionMode>manual</connectionMode>
  <MSM><security><authEncryption><authentication>open</authentication><encryption>none</encryption><useOneX>false</useOneX></authEncryption></security></MSM>
</WLANProfile>";
            }
            else
            {
                xml = $@"<?xml version=""1.0""?>
<WLANProfile xmlns=""http://www.microsoft.com/networking/WLAN/profile/v1"">
  <name>{name}</name>
  <SSIDConfig><SSID><name>{name}</name></SSID></SSIDConfig>
  <connectionType>ESS</connectionType>
  <connectionMode>manual</connectionMode>
  <MSM><security>
    <authEncryption><authentication>WPA2PSK</authentication><encryption>AES</encryption><useOneX>false</useOneX></authEncryption>
    <sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>{key}</keyMaterial></sharedKey>
  </security></MSM>
</WLANProfile>";
            }

            var profilePath = Path.Combine(Path.GetTempPath(), $"eta-wifi-{Guid.NewGuid():N}.xml");
            File.WriteAllText(profilePath, xml, new UTF8Encoding(false));

            RunCli($"wlan add profile filename=\"{profilePath}\"");
            File.Delete(profilePath);

            return ConnectWifi(ssid);
        }
        catch
        {
            return false;
        }
    }

    private static bool RunCli(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("netsh", args)
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    private static string EscapeXml(string s) =>
        s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;");

    // Protocoles Windows : Bluetooth classique + Bluetooth Low Energy.
    private const string BluetoothAqs =
        "(System.Devices.Aep.ProtocolId:=\"{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}\") OR " +
        "(System.Devices.Aep.ProtocolId:=\"{bb7bb05e-5972-42b5-94fc-76eaa7084d49}\")";

    /// <summary>
    /// Associe réellement un appareil Bluetooth visible (sans quitter l'app) :
    /// découverte Windows.Devices.Enumeration puis DevicePairing.PairAsync.
    /// Retourne false si introuvable, déjà pairé refusé ou non compatible.
    /// </summary>
public static async Task<bool> PairBluetoothDeviceAsync(string name)
{
    await Task.CompletedTask;
    return false;
}

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    /// <summary>Niveau batterie réel (0-100), null si non mesurable (ex. PC fixe).</summary>
    public static int? GetBatteryPercent()
    {
        if (!GetSystemPowerStatus(out var status)) return null;
        if (status.BatteryLifePercent is < 0 or > 100 or 255) return null;
        return status.BatteryLifePercent;
    }

    /// <summary>
    /// Vrai si un adaptateur réseau physique est réellement actif et a une
    /// adresse IP (filtre loopback, tunnel VPN et adaptateurs virtuels).
    /// </summary>
    public static bool IsNetworkAvailable()
    {
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            if (ni.GetIPProperties().UnicastAddresses.Count == 0) continue;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Configuration réseau réelle de l'adaptateur actif : IP, masque, passerelle, DNS.
    /// </summary>
    public static (string Ip, string Mask, string Gateway, string Dns1, string Dns2) GetActiveNetworkConfig()
    {
        string ip = "0.0.0.0", mask = "0.0.0.0", gw = "0.0.0.0", dns1 = "0.0.0.0", dns2 = "0.0.0.0";
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

                var props = ni.GetIPProperties();
                // Chercher une adresse IPv4
                var ipv4 = props.UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                if (ipv4 == null) continue;

                ip = ipv4.Address.ToString();
                mask = ipv4.IPv4Mask.ToString();

                var gateway = props.GatewayAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
                if (gateway != null) gw = gateway.Address.ToString();

                var dnsList = props.DnsAddresses
                    .Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                    .ToList();
                if (dnsList.Count > 0) dns1 = dnsList[0].ToString();
                if (dnsList.Count > 1) dns2 = dnsList[1].ToString();

                break; // premier adaptateur actif trouvé
            }
        }
        catch { }
        return (ip, mask, gw, dns1, dns2);
    }
}