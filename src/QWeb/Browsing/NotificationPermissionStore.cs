using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace QWeb.Browsing
{
    internal static class NotificationPermissionStore
    {
        static readonly object Gate = new object();
        static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "notification-permissions.txt");
        static readonly Dictionary<string, string> Permissions = Load();

        public static string Get(string origin)
        {
            lock (Gate) { string permission; return Permissions.TryGetValue(origin ?? "", out permission) ? permission : "default"; }
        }

        public static void Set(string origin, string permission)
        {
            if (permission != "granted" && permission != "denied") throw new ArgumentOutOfRangeException(nameof(permission));
            lock (Gate)
            {
                Permissions[origin ?? ""] = permission;
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllLines(FilePath, Permissions.Select(pair => Convert.ToBase64String(Encoding.UTF8.GetBytes(pair.Key)) + "|" + pair.Value));
            }
        }

        static Dictionary<string, string> Load()
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(FilePath)) return result;
                foreach (string line in File.ReadAllLines(FilePath))
                {
                    string[] parts = line.Split('|');
                    if (parts.Length != 2 || (parts[1] != "granted" && parts[1] != "denied")) continue;
                    try { result[Encoding.UTF8.GetString(Convert.FromBase64String(parts[0]))] = parts[1]; }
                    catch (FormatException) { }
                }
            }
            catch (IOException) { }
            return result;
        }
    }
}
