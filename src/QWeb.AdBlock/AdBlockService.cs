using QWeb.Filtering;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Reflection;
using System.Text;
using System.Linq;
using System.Threading.Tasks;

namespace QWeb.AdBlock
{
    public sealed class AdBlockService
    {
        static readonly Lazy<AdBlockService> shared = new Lazy<AdBlockService>(() => new AdBlockService());
        static readonly string DataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QWeb", "filters");
        static readonly string LegacyDataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NativeBrowser", "filters");
        readonly FilterEngine engine = new FilterEngine(FilterPreset.Balanced);
        readonly object gate = new object();
        public static AdBlockService Shared { get { return shared.Value; } }
        public FilterEngine Engine { get { return engine; } }
        readonly string settingsPath = Path.Combine(DataDirectory, "settings.txt");
        bool enabled = true;
        public bool Enabled
        {
            get { return enabled; }
            set { enabled = value; SaveSettings(); }
        }

        AdBlockService() { MigrateLegacyData(); LoadBundledLists(); LoadSettings(); UpdateDefaultLists(); }
        static void MigrateLegacyData()
        {
            try
            {
                if (!Directory.Exists(LegacyDataDirectory)) return;
                foreach (string file in Directory.GetFiles(LegacyDataDirectory, "*", SearchOption.AllDirectories))
                {
                    string relative = file.Substring(LegacyDataDirectory.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string target = Path.Combine(DataDirectory, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    if (!File.Exists(target)) File.Copy(file, target);
                }
            }
            catch (IOException) { }
        }
        public void SetPreset(FilterPreset preset) { lock (gate) engine.SetPreset(preset); SaveSettings(); }
        void LoadBundledLists()
        {
            engine.Load("QWeb basic", ReadResource("basic.txt"), FilterPreset.Basic);
            engine.Load("QWeb balanced", ReadResource("balanced.txt"), FilterPreset.Balanced);
            engine.Load("QWeb strict", ReadResource("strict.txt"), FilterPreset.Strict);
            try
            {
                if (File.Exists(Path.Combine(DataDirectory, "custom.txt"))) engine.Load("Custom", File.ReadAllText(Path.Combine(DataDirectory, "custom.txt")));
                string listDirectory = Path.Combine(DataDirectory, "lists");
                if (Directory.Exists(listDirectory))
                    foreach (string file in Directory.GetFiles(listDirectory, "*.txt"))
                    {
                        string name = Path.GetFileNameWithoutExtension(file);
                        FilterPreset minimum = name.Equals("EasyPrivacy", StringComparison.OrdinalIgnoreCase) ? FilterPreset.Balanced :
                            name.Equals("Fanboy Annoyance", StringComparison.OrdinalIgnoreCase) ? FilterPreset.Strict : FilterPreset.Basic;
                        engine.Load(name, File.ReadAllText(file), minimum);
                    }
            }
            catch (IOException) { }
        }
        void UpdateDefaultLists()
        {
            Task.Run(() =>
            {
                UpdateList("EasyList", "https://easylist.to/easylist/easylist.txt", FilterPreset.Basic);
                UpdateList("EasyPrivacy", "https://easylist.to/easylist/easyprivacy.txt", FilterPreset.Balanced);
                UpdateList("Fanboy Annoyance", "https://secure.fanboy.co.nz/fanboy-annoyance.txt", FilterPreset.Strict);
            });
        }
        void UpdateList(string name, string address, FilterPreset minimumPreset)
        {
            try
            {
                using (var client = new WebClient())
                {
                    string text = client.DownloadString(address);
                    lock (gate)
                    {
                        string directory = Path.Combine(DataDirectory, "lists");
                        Directory.CreateDirectory(directory);
                        string fileName = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)) + ".txt";
                        File.WriteAllText(Path.Combine(directory, fileName), text);
                        engine.RemoveList(name);
                        engine.Load(name, text, minimumPreset);
                    }
                }
            }
            catch (Exception) { }
        }
        static string ReadResource(string suffix)
        {
            string name = Array.Find(typeof(AdBlockService).Assembly.GetManifestResourceNames(), n => n.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase));
            using (Stream stream = typeof(AdBlockService).Assembly.GetManifestResourceStream(name))
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
        }
        void LoadSettings()
        {
            try
            {
                if (!File.Exists(settingsPath)) return;
                string[] lines = File.ReadAllLines(settingsPath);
                string enabledValue = lines.FirstOrDefault(x => x.StartsWith("enabled="));
                bool parsedEnabled;
                if (enabledValue != null && bool.TryParse(enabledValue.Substring("enabled=".Length), out parsedEnabled)) enabled = parsedEnabled;
                FilterPreset preset;
                if (Enum.TryParse(lines.FirstOrDefault(x => x.StartsWith("preset="))?.Substring("preset=".Length), true, out preset)) engine.SetPreset(preset);
            }
            catch (IOException) { }
        }
        void SaveSettings()
        {
            try { Directory.CreateDirectory(DataDirectory); File.WriteAllLines(settingsPath, new[] { "enabled=" + enabled, "preset=" + engine.Preset }); }
            catch (IOException) { }
        }

        public FilterDecision Check(Uri request, Uri page, ResourceKind kind)
        { lock (gate) return Enabled ? engine.Check(request, page, kind) : new FilterDecision { Kind = FilterDecisionKind.Clean }; }
        public int AddList(string name, string text)
        {
            lock (gate)
            {
                string directory = Path.Combine(DataDirectory, "lists");
                Directory.CreateDirectory(directory);
                string safeName = string.Concat((name ?? "list").Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                if (string.IsNullOrWhiteSpace(safeName)) safeName = "list";
                File.WriteAllText(Path.Combine(directory, safeName + ".txt"), text ?? "");
                engine.RemoveList(name);
                return engine.Load(name, text, FilterPreset.Basic);
            }
        }
        public bool AddCustomRule(string line)
        {
            NetworkFilter filter;
            if (!NetworkFilter.TryParse(line, "Custom", out filter)) return false;
            Directory.CreateDirectory(DataDirectory);
            string path = Path.Combine(DataDirectory, "custom.txt");
            File.AppendAllText(path, line + Environment.NewLine);
            lock (gate) return engine.Load("Custom", line) > 0;
        }
        public static string DownloadText(Uri uri, CancellationToken token)
        {
            using (var client = new WebClient())
            using (token.Register(client.CancelAsync)) return client.DownloadString(uri);
        }
    }
}
