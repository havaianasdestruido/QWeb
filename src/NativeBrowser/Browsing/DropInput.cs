using System;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace NativeBrowser.Browsing
{
    static class DropInput
    {
        static readonly string[] Formats = { "UniformResourceLocatorW", "UniformResourceLocator", "text/uri-list", DataFormats.UnicodeText, DataFormats.Text, "FileNameW", "FileName" };

        public static bool TryGet(IDataObject data, out string input)
        {
            input = null;
            if (data == null) return false;
            try
            {
                if (data.GetDataPresent(DataFormats.FileDrop))
                {
                    var paths = data.GetData(DataFormats.FileDrop) as string[];
                    if (paths != null && paths.Length > 0 && !string.IsNullOrWhiteSpace(paths[0]))
                    { input = paths[0].Trim(); return true; }
                }
                foreach (string format in Formats)
                {
                    if (!data.GetDataPresent(format)) continue;
                    object value = data.GetData(format);
                    string text = value as string;
                    if (text == null && value is byte[] bytes)
                        text = Decode(bytes, format.EndsWith("W", StringComparison.OrdinalIgnoreCase));
                    if (text == null && value is MemoryStream memory)
                        text = Decode(memory.ToArray(), format.EndsWith("W", StringComparison.OrdinalIgnoreCase));
                    if (text == null && value is Stream stream)
                    {
                        using (var copy = new MemoryStream()) { stream.CopyTo(copy); text = Decode(copy.ToArray(), format.EndsWith("W", StringComparison.OrdinalIgnoreCase)); }
                    }
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    foreach (string line in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string candidate = line.Trim().Trim('\0');
                        if (candidate.Length == 0 || candidate.StartsWith("#", StringComparison.Ordinal)) continue;
                        input = candidate;
                        return true;
                    }
                }
            }
            catch (Exception) { }
            return false;
        }

        static string Decode(byte[] bytes, bool unicode)
        {
            if (bytes == null || bytes.Length == 0) return null;
            if (unicode && bytes.Length >= 2) return Encoding.Unicode.GetString(bytes).TrimEnd('\0');
            return Encoding.Default.GetString(bytes).TrimEnd('\0');
        }
    }
}
