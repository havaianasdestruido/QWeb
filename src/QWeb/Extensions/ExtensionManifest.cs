using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace QWeb.Extensions
{
    public static class ExtensionPermissions
    {
        public const string Page = "page";
        public const string Clipboard = "clipboard";
        public const string Download = "download";
        public const string Http = "http";
        public const string Images = "images";
        public const string Ui = "ui";
        public const string ContextMenu = "contextMenu";

        public static readonly string[] All = { Page, Clipboard, Download, Http, Images, Ui, ContextMenu };

        public static bool IsKnown(string permission)
        {
            return All.Contains(permission, StringComparer.Ordinal);
        }

        public static string Describe(string permission)
        {
            switch (permission)
            {
                case Page: return "Read the current page (URL, title, text, selection, links, images)";
                case Clipboard: return "Write text to the clipboard";
                case Download: return "Save files to disk";
                case Http: return "Make HTTP requests";
                case Images: return "Decode and convert images";
                case Ui: return "Show messages and prompts";
                case ContextMenu: return "Add items to the page right-click menu";
                default: return permission;
            }
        }
    }

    [DataContract]
    public sealed class ExtensionMenuEntry
    {
        [DataMember(Name = "title")] public string Title { get; set; }
        [DataMember(Name = "where")] public string Where { get; set; }
        [DataMember(Name = "callback")] public string Callback { get; set; }
    }

    [DataContract]
    public sealed class ExtensionManifest
    {
        [DataMember(Name = "id")] public string Id { get; set; }
        [DataMember(Name = "name")] public string Name { get; set; }
        [DataMember(Name = "version")] public string Version { get; set; }
        [DataMember(Name = "description")] public string Description { get; set; }
        [DataMember(Name = "author")] public string Author { get; set; }
        [DataMember(Name = "main")] public string Main { get; set; }
        [DataMember(Name = "permissions")] public string[] Permissions { get; set; }
        [DataMember(Name = "contextMenu")] public ExtensionMenuEntry[] ContextMenu { get; set; }

        public string[] DeclaredPermissions
        {
            get { return Permissions ?? new string[0]; }
        }

        public bool Has(string permission)
        {
            return DeclaredPermissions.Contains(permission, StringComparer.Ordinal);
        }

        public static ExtensionManifest Parse(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
            {
                var serializer = new DataContractJsonSerializer(typeof(ExtensionManifest));
                var manifest = (ExtensionManifest)serializer.ReadObject(stream);
                if (manifest == null) throw new InvalidDataException("Empty extension manifest.");
                manifest.Id = (manifest.Id ?? "").Trim();
                manifest.Name = (manifest.Name ?? "").Trim();
                manifest.Main = (manifest.Main ?? "").Trim().Replace('\\', '/');
                if (manifest.Id.Length == 0 || !manifest.Id.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.'))
                    throw new InvalidDataException("Manifest 'id' must contain only letters, digits, '.', '_' or '-'.");
                if (manifest.Name.Length == 0) manifest.Name = manifest.Id;
                if (manifest.Main.Length == 0 || manifest.Main.StartsWith("/") || manifest.Main.Contains(".."))
                    throw new InvalidDataException("Manifest 'main' must name a Lua file inside the extension archive.");
                foreach (string p in manifest.DeclaredPermissions)
                    if (!ExtensionPermissions.IsKnown(p))
                        throw new InvalidDataException("Unknown extension permission: " + p);
                return manifest;
            }
        }
    }
}
