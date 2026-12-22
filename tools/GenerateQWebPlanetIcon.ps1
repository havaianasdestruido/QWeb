$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$source = @'
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
public static class QWebPlanetIcon {
    static byte[] Render(int size) {
        using (var bitmap = new Bitmap(size, size, PixelFormat.Format32bppArgb))
        using (var graphics = Graphics.FromImage(bitmap))
        using (var output = new MemoryStream()) {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.Clear(Color.Transparent);
            graphics.ScaleTransform(size / 128f, size / 128f);

            using (var orbit = new Pen(Color.FromArgb(215, 112, 221, 255), 5f)) {
                graphics.TranslateTransform(64, 64);
                graphics.RotateTransform(-28);
                graphics.DrawEllipse(orbit, -56, -27, 112, 54);
                graphics.ResetTransform();
                graphics.ScaleTransform(size / 128f, size / 128f);
            }

            var globe = new RectangleF(25, 25, 78, 78);
            using (var sphere = new GraphicsPath()) {
                sphere.AddEllipse(globe);
                graphics.SetClip(sphere);
                using (var ocean = new LinearGradientBrush(globe, Color.FromArgb(90, 200, 255), Color.FromArgb(12, 56, 151), 125f))
                    graphics.FillEllipse(ocean, globe);
                using (var landBrush = new SolidBrush(Color.FromArgb(83, 211, 159))) {
                    graphics.FillPolygon(landBrush, new[] { new PointF(39, 40), new PointF(49, 34), new PointF(58, 38), new PointF(55, 45), new PointF(63, 50), new PointF(58, 58), new PointF(52, 56), new PointF(47, 68), new PointF(42, 62), new PointF(44, 53), new PointF(36, 49) });
                    graphics.FillPolygon(landBrush, new[] { new PointF(68, 37), new PointF(78, 34), new PointF(89, 41), new PointF(86, 47), new PointF(94, 53), new PointF(88, 59), new PointF(83, 55), new PointF(77, 64), new PointF(69, 59), new PointF(72, 50), new PointF(65, 46) });
                    graphics.FillPolygon(landBrush, new[] { new PointF(63, 65), new PointF(72, 62), new PointF(78, 71), new PointF(74, 83), new PointF(68, 91), new PointF(63, 84), new PointF(60, 75) });
                }
                using (var grid = new Pen(Color.FromArgb(150, 205, 242, 255), 1.7f)) {
                    graphics.DrawEllipse(grid, 44, 25, 40, 78);
                    graphics.DrawEllipse(grid, 25, 44, 78, 40);
                    graphics.DrawLine(grid, 26, 64, 102, 64);
                }
                graphics.ResetClip();
            }
            using (var edge = new Pen(Color.FromArgb(230, 14, 48, 113), 3f)) graphics.DrawEllipse(edge, globe);

            using (var satelliteLine = new Pen(Color.FromArgb(245, 205, 235, 255), 3f)) {
                graphics.DrawLine(satelliteLine, 91, 34, 103, 21);
                graphics.DrawLine(satelliteLine, 99, 17, 107, 25);
            }
            using (var satellite = new SolidBrush(Color.FromArgb(255, 245, 250, 255)))
            using (var satelliteEdge = new Pen(Color.FromArgb(255, 33, 111, 202), 2f)) {
                graphics.FillEllipse(satellite, 99, 15, 12, 12);
                graphics.DrawEllipse(satelliteEdge, 99, 15, 12, 12);
            }
            bitmap.Save(output, ImageFormat.Png);
            return output.ToArray();
        }
    }

    public static void Save(string path, string previewPath) {
        int[] sizes = new[] { 16, 24, 32, 48, 64, 128 };
        byte[][] images = Array.ConvertAll(sizes, Render);
        using (var stream = File.Create(path))
        using (var writer = new BinaryWriter(stream)) {
            writer.Write((ushort)0); writer.Write((ushort)1); writer.Write((ushort)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            for (int i = 0; i < sizes.Length; i++) {
                writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i])); writer.Write((byte)(sizes[i] == 256 ? 0 : sizes[i]));
                writer.Write((byte)0); writer.Write((byte)0); writer.Write((ushort)1); writer.Write((ushort)32);
                writer.Write((uint)images[i].Length); writer.Write((uint)offset); offset += images[i].Length;
            }
            foreach (byte[] image in images) writer.Write(image);
        }
        using (var preview = new MemoryStream(images[5]))
        using (var bitmap = new Bitmap(preview)) bitmap.Save(previewPath, ImageFormat.Png);
    }
}
'@
Add-Type -TypeDefinition $source -ReferencedAssemblies System.Drawing
$assetDirectory = Join-Path $PSScriptRoot '..\src\QWeb\Assets'
New-Item -ItemType Directory -Force $assetDirectory | Out-Null
[QWebPlanetIcon]::Save((Join-Path $assetDirectory 'qweb-planet.ico'), (Join-Path $PSScriptRoot '..\tmp\qweb-planet-preview.png'))
