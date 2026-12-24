using QWeb.Browsing;
using System;
using System.IO;
using System.Windows.Forms;

namespace QWeb.Extensions
{
    /// <summary>Native bridge backing the Lua API. Re-checks manifest on every call.</summary>
    public sealed class ExtensionApi
    {
        readonly ExtensionManifest manifest;
        readonly Func<ExtensionContext> context;

        public ExtensionApi(ExtensionManifest manifest, Func<ExtensionContext> context)
        {
            this.manifest = manifest;
            this.context = context;
        }

        void Require(string permission)
        {
            if (!manifest.Has(permission))
                throw new UnauthorizedAccessException("Extension '" + manifest.Id + "' did not declare '" + permission + "'.");
        }

        ExtensionContext Context()
        {
            Require(ExtensionPermissions.Page);
            return context == null ? new ExtensionContext() : context() ?? new ExtensionContext();
        }

        public void Log(string message)
        {
            BrowserLog.Write("extension", "[" + manifest.Id + "] " + (message ?? ""));
        }

        public string PageUrl() { return Context().Url; }
        public string PageTitle() { return Context().Title; }
        public string PageText() { return Context().PageText; }
        public string SelectedText() { return Context().SelectedText; }
        public string ContextTag() { return Context().ContextTag; }
        public string ContextSrc() { return Context().ContextSrc; }
        public string ContextHref() { return Context().ContextHref; }
        public string ContextAlt() { return Context().ContextAlt; }
        public string PageLinks() { return string.Join("\n", Context().Links); }
        public string PageImages() { return string.Join("\n", Context().Images); }

        public void ClipboardSetText(string text)
        {
            Require(ExtensionPermissions.Clipboard);
            Clipboard.SetText(text ?? "");
        }

        public void UiAlert(string message)
        {
            Require(ExtensionPermissions.Ui);
            MessageBox.Show(message ?? "", manifest.Name ?? "QWeb extension", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        public bool UiConfirm(string message)
        {
            Require(ExtensionPermissions.Ui);
            return MessageBox.Show(message ?? "", manifest.Name ?? "QWeb extension",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }

        Uri PageUri()
        {
            Uri result;
            return Uri.TryCreate(Context().Url, UriKind.Absolute, out result) ? result : null;
        }

        public byte[] HttpGetBytes(string url)
        {
            Require(ExtensionPermissions.Http);
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) throw new ArgumentException("Invalid URL: " + url);
            var result = Fetcher.FetchAsync(new NavRequest { Uri = uri, PageUri = PageUri() },
                System.Threading.CancellationToken.None).GetAwaiter().GetResult();
            return result.Data;
        }

        public string HttpGet(string url)
        {
            Require(ExtensionPermissions.Http);
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) throw new ArgumentException("Invalid URL: " + url);
            var result = Fetcher.FetchAsync(new NavRequest { Uri = uri, PageUri = PageUri() },
                System.Threading.CancellationToken.None).GetAwaiter().GetResult();
            return Fetcher.Decode(result.Data, result.Charset);
        }

        public bool SaveBytes(byte[] data, string suggestedName)
        {
            Require(ExtensionPermissions.Download);
            if (data == null) return false;
            using (var dialog = new SaveFileDialog())
            {
                dialog.FileName = SafeFileName(suggestedName, "download.bin");
                dialog.Filter = "All files (*.*)|*.*";
                if (dialog.ShowDialog() != DialogResult.OK) return false;
                File.WriteAllBytes(dialog.FileName, data);
                return true;
            }
        }

        public byte[] ImagesToPng(byte[] data)
        {
            Require(ExtensionPermissions.Images);
            return ExtensionImageConverter.ToPng(data);
        }

        public bool ImagesConvertAndSave(string url, string suggestedName)
        {
            Require(ExtensionPermissions.Images);
            Require(ExtensionPermissions.Download);
            byte[] png = ExtensionImageConverter.ToPng(HttpGetBytes(url));
            return SaveBytes(png, ExtensionImageConverter.PngFileName(url, suggestedName));
        }

        public static string SafeFileName(string name, string fallback)
        {
            string value = (name ?? "").Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) value = value.Replace(c, '_');
            value = value.Replace("/", "_").Replace("\\", "_").Replace(":", "_");
            return value.Length == 0 ? fallback : value;
        }
    }
}
