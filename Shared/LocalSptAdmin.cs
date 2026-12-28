using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using ConfigurationManagerZhCn;
using Microsoft.Win32.SafeHandles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

internal static class LocalSptAdmin
{
    internal static bool IsLoopback(Uri address) =>
        address != null && (IsLocalhost(address) ||
            IPAddress.TryParse(address.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip));

    private static bool IsLocalhost(Uri address) => address.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

    internal static Uri NormalizeLocalhost(Uri address)
    {
        if (!IsLocalhost(address)) return address;
        var ipv6Only = Environment.OSVersion.Platform == PlatformID.Win32NT &&
            ListeningProcess(IPAddress.Loopback, address.Port) == 0 &&
            ListeningProcess(IPAddress.IPv6Loopback, address.Port) != 0;
        return new UriBuilder(address) { Host = ipv6Only ? "[::1]" : "127.0.0.1" }.Uri;
    }

    internal static string ReadKey(Uri address)
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT || !IsLoopback(address)) return null;
        try
        {
            var addresses = IsLocalhost(address) ? Dns.GetHostAddresses(address.Host) :
                new[] { IPAddress.Parse(address.Host.Trim('[', ']')) };
            if (addresses.Length == 0 || addresses.Any(ip => !IPAddress.IsLoopback(ip))) return null;
            var processId = ListeningProcess(addresses, address.Port);
            if (processId == 0) return null;
            const uint queryLimitedInformation = 0x1000;
            using (var process = OpenProcess(queryLimitedInformation, false, processId))
            {
                if (process.IsInvalid) return null;
                var imagePath = new StringBuilder(32768);
                var size = imagePath.Capacity;
                if (!QueryFullProcessImageName(process, 0, imagePath, ref size)) return null;
                return ReadProcessKey(imagePath.ToString(), addresses, address.Port, processId);
            }
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception
            || ex is ArgumentException || ex is InvalidOperationException || ex is JsonException)
        {
            return null;
        }
    }

    private static string ReadProcessKey(string image, IPAddress[] addresses, int port, int processId)
    {
        if (!string.Equals(Path.GetFileName(image), "SPT.Server.exe", StringComparison.OrdinalIgnoreCase))
            return null;
        var mods = Path.Combine(Path.GetDirectoryName(image), "user", "mods");
        if (!Directory.Exists(mods)) return null;
        var candidates = Directory.EnumerateDirectories(mods)
            .Where(path => File.Exists(Path.Combine(path, "SimpleTranslatorCS.dll")))
            .Select(path => Path.Combine(path, "workbench-admin.jsonc"))
            .Where(File.Exists).Take(2).ToArray();
        if (candidates.Length != 1) return null;
        var keyPath = candidates[0];
        WebWorkbenchFiles.RequireUnlinkedPath(keyPath);
        using (var input = new FileStream(keyPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (var reader = new StreamReader(input))
        using (var json = new JsonTextReader(reader) { MaxDepth = 8 })
        {
            if (input.Length > 8192) return null;
            var key = ((string)JObject.Load(json, new JsonLoadSettings
                { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error })["adminKey"])?.Trim();
            return !string.IsNullOrEmpty(key) && key.Length <= 256 && ListeningProcess(addresses, port) == processId ? key : null;
        }
    }

    private static int ListeningProcess(IPAddress[] addresses, int port)
    {
        var owners = addresses.Select(ip => ListeningProcess(ip, port)).Where(pid => pid != 0).Distinct().Take(2).ToArray();
        return owners.Length == 1 ? owners[0] : 0;
    }

    private static int ListeningProcess(IPAddress address, int port)
    {
        // The owner PID ties the credential to the SPT installation actually listening on this address.
        bool v6 = address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6;
        int family = v6 ? 23 : 2; // Windows AF_INET6 / AF_INET
        const int listenersWithPid = 3;
        const int insufficientBuffer = 122;
        uint size = 0;
        if (GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, listenersWithPid, 0) != insufficientBuffer)
            return 0;
        for (var attempt = 0; attempt < 3 && size >= 4 && size <= 8 * 1024 * 1024; attempt++)
        {
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                var result = GetExtendedTcpTable(buffer, ref size, false, family, listenersWithPid, 0);
                if (result == insufficientBuffer) continue;
                if (result != 0) return 0;
                var count = Marshal.ReadInt32(buffer);
                var stride = v6 ? 56 : 24;
                if (count < 0 || count > (size - 4) / stride) return 0;
                var owner = 0;
                var bytes = new byte[v6 ? 16 : 4];
                for (var index = 0; index < count; index++)
                {
                    var row = IntPtr.Add(buffer, 4 + index * stride);
                    var offset = v6 ? 20 : 8;
                    if ((Marshal.ReadByte(row, offset) << 8 | Marshal.ReadByte(row, offset + 1)) != port) continue;
                    Marshal.Copy(IntPtr.Add(row, v6 ? 0 : 4), bytes, 0, bytes.Length);
                    var local = new IPAddress(bytes);
                    if (!local.Equals(address) && !local.Equals(v6 ? IPAddress.IPv6Any : IPAddress.Any)) continue;
                    var pid = Marshal.ReadInt32(row, v6 ? 52 : 20);
                    if (owner != 0 && owner != pid) return 0;
                    owner = pid;
                }
                return owner;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        return 0;
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref uint size,
        [MarshalAs(UnmanagedType.Bool)] bool ordered, int family, int tableClass, uint reserved);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint desiredAccess, [MarshalAs(UnmanagedType.Bool)] bool inheritHandle, int processId);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder path, ref int size);
}
