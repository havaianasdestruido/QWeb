using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace QWeb.Browsing
{
    public enum CookiePolicy { AllowAll, FirstPartyOnly, BlockAll }

    [DataContract]
    public sealed class SavedCookie
    {
        [DataMember] public string Domain { get; set; }
        [DataMember] public string Name { get; set; }
        [DataMember] public string Value { get; set; }
        [DataMember] public string Path { get; set; }
        [DataMember] public bool Secure { get; set; }
        [DataMember] public bool HttpOnly { get; set; }
        [DataMember] public long ExpiresUtcTicks { get; set; }
    }

    [DataContract]
    public sealed class BrowserBackup
    {
        [DataMember] public string Format { get; set; } = "QWebBackup";
        [DataMember] public int Version { get; set; } = 1;
        [DataMember] public string CreatedUtc { get; set; }
        [DataMember] public string CookiePolicy { get; set; }
        [DataMember] public List<SavedCookie> Cookies { get; set; } = new List<SavedCookie>();
        [DataMember] public List<string[]> Favorites { get; set; } = new List<string[]>();
    }

    static class BrowserCookies
    {
        static readonly object Gate = new object();
        static CookieContainer persistent = new CookieContainer();
        static readonly HashSet<string> Hosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QWeb");
        static readonly string LegacyDirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NativeBrowser");
        static readonly string CookiePath = Path.Combine(DirectoryPath, "cookies.json");
        static readonly string PolicyPath = Path.Combine(DirectoryPath, "cookie-policy.txt");
        static CookiePolicy policy;
        static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        static BrowserCookies()
        {
            MigrateLegacyFile("cookies.json");
            MigrateLegacyFile("cookie-policy.txt");
            policy = CookiePolicy.AllowAll;
            try
            {
                CookiePolicy parsed;
                if (Enum.TryParse(File.Exists(PolicyPath) ? File.ReadAllText(PolicyPath).Trim() : "AllowAll", true, out parsed)) policy = parsed;
                if (File.Exists(CookiePath)) ImportSaved(Deserialize< List<SavedCookie> >(File.ReadAllBytes(CookiePath)));
            }
            catch (Exception) { }
        }

        static void MigrateLegacyFile(string name)
        {
            string oldPath = Path.Combine(LegacyDirectoryPath, name), newPath = Path.Combine(DirectoryPath, name);
            try { if (!File.Exists(newPath) && File.Exists(oldPath)) { Directory.CreateDirectory(DirectoryPath); File.Copy(oldPath, newPath); } }
            catch (IOException) { }
        }

        public static CookiePolicy Policy { get { lock (Gate) return policy; } }
        public static void SetPolicy(CookiePolicy value)
        {
            lock (Gate)
            {
                policy = value;
                Directory.CreateDirectory(DirectoryPath);
                File.WriteAllText(PolicyPath, value.ToString());
            }
        }

        public static CookieContainer ForRequest(Uri request, Uri page)
        {
            lock (Gate)
            {
                bool firstParty = page == null || SameSite(page.Host, request.Host);
                if (policy == CookiePolicy.AllowAll || policy == CookiePolicy.FirstPartyOnly && firstParty)
                {
                    Hosts.Add(request.GetLeftPart(UriPartial.Authority));
                    return persistent;
                }
                return new CookieContainer();
            }
        }

        public static void Capture(Uri responseUri, bool persistentRequest)
        {
            if (!persistentRequest) return;
            lock (Gate)
            {
                Hosts.Add(responseUri.GetLeftPart(UriPartial.Authority));
                SaveCookies(Snapshot());
            }
        }

        public static bool IsPersistent(CookieContainer container) { lock (Gate) return ReferenceEquals(container, persistent); }

        public static List<SavedCookie> Snapshot()
        {
            lock (Gate)
            {
                var result = new Dictionary<string, SavedCookie>(StringComparer.OrdinalIgnoreCase);
                foreach (string authority in Hosts)
                {
                    Uri uri;
                    if (!Uri.TryCreate(authority, UriKind.Absolute, out uri)) continue;
                    foreach (Cookie cookie in persistent.GetCookies(uri))
                    {
                        var item = new SavedCookie
                        {
                            Domain = cookie.Domain,
                            Name = cookie.Name,
                            Value = cookie.Value,
                            Path = cookie.Path,
                            Secure = cookie.Secure,
                            HttpOnly = cookie.HttpOnly,
                            ExpiresUtcTicks = cookie.Expires == DateTime.MinValue ? 0 : cookie.Expires.ToUniversalTime().Ticks
                        };
                        result[item.Domain + "\n" + item.Path + "\n" + item.Name] = item;
                    }
                }
                return result.Values.Where(x => x.ExpiresUtcTicks == 0 || x.ExpiresUtcTicks > DateTime.UtcNow.Ticks).ToList();
            }
        }

        public static void ImportSaved(IEnumerable<SavedCookie> cookies)
        {
            lock (Gate)
            {
                foreach (SavedCookie item in cookies ?? Enumerable.Empty<SavedCookie>())
                {
                    if (item == null || string.IsNullOrWhiteSpace(item.Domain) || string.IsNullOrEmpty(item.Name)) continue;
                    try
                    {
                        string domain = item.Domain.Trim();
                        string host = domain.TrimStart('.');
                        if (host.Length == 0) continue;
                        var cookie = new Cookie(item.Name, item.Value ?? "", string.IsNullOrEmpty(item.Path) ? "/" : item.Path, domain)
                        { Secure = item.Secure, HttpOnly = item.HttpOnly };
                        if (item.ExpiresUtcTicks > 0) cookie.Expires = new DateTime(item.ExpiresUtcTicks, DateTimeKind.Utc).ToLocalTime();
                        persistent.Add(cookie);
                        Hosts.Add("https://" + host);
                    }
                    catch (Exception) { }
                }
                SaveCookies(Snapshot());
            }
        }

        public static int ImportNetscape(string text)
        {
            var cookies = new List<SavedCookie>();
            foreach (string raw in (text ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = raw;
                bool httpOnly = line.StartsWith("#HttpOnly_", StringComparison.OrdinalIgnoreCase);
                if (httpOnly) line = line.Substring("#HttpOnly_".Length);
                else if (line.StartsWith("#")) continue;
                string[] fields = line.Split('\t');
                if (fields.Length < 7 || !double.TryParse(fields[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double seconds)) continue;
                long ticks = 0;
                if (seconds > 0) ticks = UnixEpoch.AddSeconds(seconds).Ticks;
                cookies.Add(new SavedCookie
                {
                    Domain = fields[1].Equals("TRUE", StringComparison.OrdinalIgnoreCase) ? "." + fields[0].TrimStart('.') : fields[0].TrimStart('.'),
                    Path = fields[2],
                    Secure = fields[3].Equals("TRUE", StringComparison.OrdinalIgnoreCase),
                    ExpiresUtcTicks = ticks,
                    Name = fields[5],
                    Value = fields[6],
                    HttpOnly = httpOnly
                });
            }
            ImportSaved(cookies);
            return cookies.Count;
        }

        public static string ExportNetscape()
        {
            var sb = new StringBuilder("# Netscape HTTP Cookie File\r\n");
            foreach (SavedCookie c in Snapshot())
                sb.Append(c.Domain).Append('\t').Append(c.Domain.StartsWith(".") ? "TRUE" : "FALSE").Append('\t')
                    .Append(string.IsNullOrEmpty(c.Path) ? "/" : c.Path).Append('\t').Append(c.Secure ? "TRUE" : "FALSE").Append('\t')
                    .Append(c.ExpiresUtcTicks == 0 ? "0" : new DateTime(c.ExpiresUtcTicks, DateTimeKind.Utc).Subtract(UnixEpoch).TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture))
                    .Append('\t').Append(c.Name).Append('\t').Append(c.Value).Append("\r\n");
            return sb.ToString();
        }

        public static void Clear()
        {
            lock (Gate)
            {
                persistent = new CookieContainer();
                Hosts.Clear();
                try { if (File.Exists(CookiePath)) File.Delete(CookiePath); } catch (IOException) { }
            }
        }

        static void SaveCookies(List<SavedCookie> cookies)
        {
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllBytes(CookiePath, Serialize(cookies));
        }
        internal static byte[] Serialize<T>(T value)
        {
            var serializer = new DataContractJsonSerializer(typeof(T));
            using (var stream = new MemoryStream()) { serializer.WriteObject(stream, value); return stream.ToArray(); }
        }
        internal static T Deserialize<T>(byte[] value)
        {
            var serializer = new DataContractJsonSerializer(typeof(T));
            using (var stream = new MemoryStream(value)) return (T)serializer.ReadObject(stream);
        }
        static bool SameSite(string a, string b)
        {
            string[] x = a.ToLowerInvariant().Split('.'), y = b.ToLowerInvariant().Split('.');
            return x.Length >= 2 && y.Length >= 2 && x[x.Length - 2] == y[y.Length - 2] && x[x.Length - 1] == y[y.Length - 1];
        }
    }

    public static class BrowserDataBackup
    {
        public static void Export(string path, IEnumerable<string[]> favorites)
        {
            var data = new BrowserBackup
            {
                Format = "QWebBackup",
                CreatedUtc = DateTime.UtcNow.ToString("o"),
                CookiePolicy = BrowserCookies.Policy.ToString(),
                Cookies = BrowserCookies.Snapshot(),
                Favorites = (favorites ?? Enumerable.Empty<string[]>()).Where(x => x != null && x.Length >= 2).Select(x => new[] { x[0], x[1] }).ToList()
            };
            File.WriteAllBytes(path, BrowserCookies.Serialize(data));
        }

        public static BrowserBackup Import(string path)
        {
            BrowserBackup data = BrowserCookies.Deserialize<BrowserBackup>(File.ReadAllBytes(path));
            if (data == null || data.Version != 1 || (data.Format != "QWebBackup" && data.Format != "NativeBrowserBackup")) throw new InvalidDataException("Unsupported browser backup format or version.");
            BrowserCookies.Clear();
            BrowserCookies.ImportSaved(data.Cookies);
            CookiePolicy policy;
            if (Enum.TryParse(data.CookiePolicy, true, out policy)) BrowserCookies.SetPolicy(policy);
            return data;
        }

        public static int ImportNetscape(string path) { return BrowserCookies.ImportNetscape(File.ReadAllText(path)); }
        public static string ExportNetscape() { return BrowserCookies.ExportNetscape(); }
        public static CookiePolicy Policy { get { return BrowserCookies.Policy; } }
        public static void SetPolicy(CookiePolicy policy) { BrowserCookies.SetPolicy(policy); }
        public static void ClearCookies() { BrowserCookies.Clear(); }
    }
}
