using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using System.IO;

namespace QWeb.Imaging
{
    /// <summary>Decodes supported image formats and encodes PNG data.</summary>
    public static class ImageCodec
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
    }
}
