using QWeb.Browsing;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace QWeb.Extensions
{
    /// <summary>Loads .zip Lua extensions and gates APIs on manifest permissions.</summary>
    public sealed class ExtensionManager
    {
        public static readonly ExtensionManager Shared = new ExtensionManager();

        public static readonly string ExtensionDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "Extensions");
        static readonly string StateFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QWeb", "extensions-state.txt");

        readonly Dictionary<string, ExtensionRuntime> runtimes = new Dictionary<string, ExtensionRuntime>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, bool> enabled = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> accepted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool initialized;

        public ExtensionContext CurrentContext { get; set; }
        public IEnumerable<ExtensionRuntime> Extensions { get { return runtimes.Values; } }

        ExtensionContext GetContext() { return CurrentContext ?? new ExtensionContext(); }

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            LoadState();
            var assembly = typeof(ExtensionManager).Assembly;
            foreach (string name in assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith("QWeb.Extensions.BuiltIn.", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                .OrderBy(n => n))
            {
                using (var stream = assembly.GetManifestResourceStream(name))
                {
                    string label = name.Substring("QWeb.Extensions.BuiltIn.".Length, name.Length - "QWeb.Extensions.BuiltIn.".Length - 4);
                    try { LoadZip(stream, label, true); }
                    catch (Exception ex) { BrowserLog.Write("extension", "Failed to load built-in " + label, ex); }
                }
            }
            if (Directory.Exists(ExtensionDirectory))
                foreach (string file in Directory.GetFiles(ExtensionDirectory, "*.zip").OrderBy(f => f))
                {
                    try
                    {
                        using (var stream = File.OpenRead(file))
                            LoadZip(stream, Path.GetFileName(file), true);
                    }
                    catch (Exception ex) { BrowserLog.Write("extension", "Failed to load " + file, ex); }
                }
        }

        public void Reload()
        {
            foreach (var runtime in runtimes.Values) runtime.Dispose();
            runtimes.Clear();
            initialized = false;
            Initialize();
        }

        public ExtensionRuntime LoadZip(Stream zipStream, string label, bool interactive)
        {
            string manifestJson, mainSource;
            using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, true))
            {
                ZipArchiveEntry manifestEntry = FindEntry(archive, "manifest.json");
                if (manifestEntry == null) throw new InvalidDataException("Extension archive missing manifest.json: " + label);
                using (var reader = new StreamReader(manifestEntry.Open(), Encoding.UTF8))
                    manifestJson = reader.ReadToEnd();
                ExtensionManifest parsed = ExtensionManifest.Parse(manifestJson);
                ZipArchiveEntry mainEntry = FindEntry(archive, parsed.Main);
                if (mainEntry == null) throw new InvalidDataException("Extension archive missing " + parsed.Main);
                using (var reader = new StreamReader(mainEntry.Open(), Encoding.UTF8))
                    mainSource = reader.ReadToEnd();
                return Load(parsed, mainSource, label, interactive);
            }
        }

        static ZipArchiveEntry FindEntry(ZipArchive archive, string name)
        {
            string clean = (name ?? "").Replace('\\', '/').TrimStart('/');
            var entry = archive.GetEntry(clean);
            if (entry != null) return entry;
            return archive.Entries.FirstOrDefault(e =>
                string.Equals(e.FullName.Replace('\\', '/').TrimStart('/'), clean, StringComparison.OrdinalIgnoreCase));
        }

        public ExtensionRuntime Load(ExtensionManifest manifest, string mainSource, string label, bool interactive)
        {
            if (runtimes.ContainsKey(manifest.Id)) return runtimes[manifest.Id];
            bool previouslyEnabled;
            if (interactive && enabled.TryGetValue(manifest.Id, out previouslyEnabled) && !previouslyEnabled) return null;
            string signature = string.Join(",", manifest.DeclaredPermissions.OrderBy(p => p, StringComparer.Ordinal));
            string previous;
            bool hasAcceptedPermissions = accepted.TryGetValue(manifest.Id, out previous) && previous == signature;
            bool allow = !interactive || hasAcceptedPermissions;
            if (interactive && !hasAcceptedPermissions)
                allow = PromptForPermissions(manifest);
            if (!allow)
            {
                enabled[manifest.Id] = false;
                SaveState();
                return null;
            }
            accepted[manifest.Id] = signature;
            if (!enabled.ContainsKey(manifest.Id)) enabled[manifest.Id] = true;
            var runtime = new ExtensionRuntime(manifest, mainSource, label, GetContext);
            runtimes[manifest.Id] = runtime;
            SaveState();
            BrowserLog.Write("extension", "Loaded " + manifest.Id + " v" + (manifest.Version ?? "?") +
                " permissions=" + signature + " ok=" + runtime.Loaded);
            return runtime;
        }

        static bool PromptForPermissions(ExtensionManifest manifest)
        {
            string[] perms = manifest.DeclaredPermissions;
            var lines = new StringBuilder();
            lines.AppendLine("Extension: " + manifest.Name + " (" + manifest.Id + ")");
            if (!string.IsNullOrEmpty(manifest.Description)) lines.AppendLine(manifest.Description);
            lines.AppendLine();
            lines.AppendLine("This extension requests access to:");
            if (perms.Length == 0) lines.AppendLine("  - No browser APIs");
            foreach (string p in perms) lines.AppendLine("  - " + ExtensionPermissions.Describe(p));
            lines.AppendLine();
            lines.AppendLine("Only the APIs listed above will be available to this extension.");
            return MessageBox.Show(lines.ToString(), "QWeb extension permissions",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        void LoadState()
        {
            enabled.Clear();
            accepted.Clear();
            if (!File.Exists(StateFile)) return;
            foreach (string line in File.ReadAllLines(StateFile))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq), value = line.Substring(eq + 1);
                if (key.StartsWith("enabled:", StringComparison.OrdinalIgnoreCase))
                    enabled[key.Substring(8)] = value.Equals("1", StringComparison.Ordinal);
                else if (key.StartsWith("perms:", StringComparison.OrdinalIgnoreCase))
                    accepted[key.Substring(6)] = value;
            }
        }

        void SaveState()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(StateFile));
                var lines = new List<string>();
                foreach (var pair in enabled) lines.Add("enabled:" + pair.Key + "=" + (pair.Value ? "1" : "0"));
                foreach (var pair in accepted) lines.Add("perms:" + pair.Key + "=" + pair.Value);
                File.WriteAllLines(StateFile, lines, Encoding.UTF8);
            }
            catch (Exception ex) { BrowserLog.Write("extension", "Failed to save extension state", ex); }
        }

        public bool InstallZip(string path)
        {
            Directory.CreateDirectory(ExtensionDirectory);
            string target = Path.Combine(ExtensionDirectory, Path.GetFileName(path));
            File.Copy(path, target, true);
            using (var stream = File.OpenRead(target))
            {
                var runtime = LoadZip(stream, Path.GetFileName(path), true);
                if (runtime == null) { File.Delete(target); return false; }
                return runtime.Loaded;
            }
        }

        public void SetEnabled(string id, bool value)
        {
            if (value && !runtimes.ContainsKey(id))
            {
                enabled[id] = true;
                LoadById(id, true);
                return;
            }
            enabled[id] = value;
            if (!value && runtimes.ContainsKey(id)) { runtimes[id].Dispose(); runtimes.Remove(id); }
            SaveState();
        }

        void LoadById(string id, bool interactive)
        {
            var assembly = typeof(ExtensionManager).Assembly;
            foreach (string name in assembly.GetManifestResourceNames()
                .Where(n => n.StartsWith("QWeb.Extensions.BuiltIn.", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)))
            {
                using (var stream = assembly.GetManifestResourceStream(name))
                    if (TryLoadMatching(stream, id, interactive)) return;
            }
            if (Directory.Exists(ExtensionDirectory))
                foreach (string file in Directory.GetFiles(ExtensionDirectory, "*.zip"))
                {
                    using (var stream = File.OpenRead(file))
                        if (TryLoadMatching(stream, id, interactive)) return;
                }
            enabled[id] = false;
            SaveState();
        }

        static bool TryLoadMatching(Stream stream, string id, bool interactive)
        {
            try
            {
                using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, true))
                {
                    var entry = FindEntry(archive, "manifest.json");
                    if (entry == null) return false;
                    using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
                    {
                        var m = ExtensionManifest.Parse(reader.ReadToEnd());
                        if (!string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)) return false;
                    }
                }
                stream.Position = 0;
                return ExtensionManager.Shared.LoadZip(stream, id, interactive) != null;
            }
            catch (Exception ex) { BrowserLog.Write("extension", "Could not enable " + id, ex); return false; }
        }

        public bool IsEnabled(string id)
        {
            return !enabled.TryGetValue(id, out bool value) || value;
        }

        public IList<ExtensionMenuAction> BuildMenu()
        {
            var items = new List<ExtensionMenuAction>();
            foreach (var runtime in runtimes.Values)
            {
                if (!IsEnabled(runtime.Manifest.Id) || !runtime.Loaded) continue;
                if (runtime.Manifest.Has(ExtensionPermissions.ContextMenu) && runtime.Manifest.ContextMenu != null)
                    foreach (var entry in runtime.Manifest.ContextMenu)
                        if (entry != null && !string.IsNullOrWhiteSpace(entry.Title)
                            && (string.IsNullOrEmpty(entry.Where) || entry.Where.Equals("page", StringComparison.OrdinalIgnoreCase)))
                            items.Add(new ExtensionMenuAction(runtime, entry.Title, entry.Callback ?? "on_context_menu"));
                foreach (var item in runtime.DynamicMenuItems)
                    items.Add(item);
            }
            return items;
        }
    }
}
