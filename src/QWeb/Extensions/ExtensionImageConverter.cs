using QWeb.Browsing;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using System;
using System.IO;

namespace QWeb.Extensions
{
    /// <summary>Decodes common web image formats (including WebP) and saves as PNG.</summary>
    public static class ExtensionImageConverter
    {
        public static byte[] ToPng(byte[] data)
        {
            if (data == null || data.Length == 0) throw new InvalidDataException("Empty image data.");
            using (var image = Image.Load(data))
            using (var output = new MemoryStream())
            {
                image.Save(output, new PngEncoder());
                return output.ToArray();
            }
        }

        public static byte[] ToPng(string url, Func<string, byte[]> fetch)
        {
            if (fetch == null) throw new ArgumentNullException("fetch");
            return ToPng(fetch(url));
        }

        public static string PngFileName(string source, string suggested)
        {
            string name = suggested;
            if (string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(source))
            {
                Uri uri;
                if (Uri.TryCreate(source, UriKind.Absolute, out uri))
                {
                    string last = uri.AbsolutePath.TrimEnd('/');
                    int slash = last.LastIndexOf('/');
                    name = slash >= 0 ? last.Substring(slash + 1) : last;
                }
            }
            name = ExtensionApi.SafeFileName(name, "image");
            int dot = name.LastIndexOf('.');
            if (dot > 0) name = name.Substring(0, dot);
            if (string.IsNullOrEmpty(name)) name = "image";
            return name + ".png";
        }
    }
}
