using NativeBrowser.Core;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Windows.Forms;

namespace NativeBrowser.Browsing
{
    public sealed partial class NativeWebView
    {
        void OfferDownload(FetchResult r)
        {
            string name = Path.GetFileName(r.FinalUri.LocalPath);
            if (string.IsNullOrEmpty(name)) name = "download";
            if (MessageBox.Show(FindForm(), "This content (" + (r.MediaType == "" ? "unknown type" : r.MediaType) + ") can't be displayed.\r\nSave '" + name + "'?",
                    "NativeBrowser", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            using (var dlg = new SaveFileDialog { FileName = name })
                if (dlg.ShowDialog(FindForm()) == DialogResult.OK) File.WriteAllBytes(dlg.FileName, r.Data);
        }

        void ShowPdfActions(FetchResult r)
        {
            string name = Path.GetFileName(r.FinalUri.LocalPath);
            if (string.IsNullOrWhiteSpace(name)) name = "document.pdf";
            if (!name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) name += ".pdf";
            using (var dialog = new Form
            {
                Text = "PDF document",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(390, 158),
                Font = new Font("Segoe UI", 9f)
            })
            {
                var message = new Label { Text = "What would you like to do with this PDF?", AutoSize = true, Location = new Point(18, 18) };
                var source = new Label { Text = name, AutoEllipsis = true, Location = new Point(18, 47), Size = new Size(350, 20), ForeColor = Color.DimGray };
                var open = new Button { Text = "Open PDF", Location = new Point(18, 92), Size = new Size(92, 32), DialogResult = DialogResult.Yes };
                var save = new Button { Text = "Download", Location = new Point(116, 92), Size = new Size(92, 32), DialogResult = DialogResult.No };
                var print = new Button { Text = "Print", Location = new Point(214, 92), Size = new Size(72, 32), DialogResult = DialogResult.Retry };
                var cancel = new Button { Text = "Cancel", Location = new Point(292, 92), Size = new Size(76, 32), DialogResult = DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[] { message, source, open, save, print, cancel });
                dialog.AcceptButton = open; dialog.CancelButton = cancel;
                DialogResult action = dialog.ShowDialog(FindForm());
                if (action == DialogResult.Cancel) return;
                string path = null;
                if (action == DialogResult.No)
                {
                    using (var saveDialog = new SaveFileDialog { FileName = name, Filter = "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*", DefaultExt = "pdf" })
                        if (saveDialog.ShowDialog(FindForm()) == DialogResult.OK)
                        {
                            File.WriteAllBytes(saveDialog.FileName, r.Data);
                            SetStatus("PDF saved");
                        }
                    return;
                }
                if (action == DialogResult.Yes || action == DialogResult.Retry)
                {
                    path = Path.Combine(Path.GetTempPath(), "NativeBrowser-" + Guid.NewGuid().ToString("N") + "-" + name);
                    File.WriteAllBytes(path, r.Data);
                    try
                    {
                        Process.Start(new ProcessStartInfo(path)
                        {
                            UseShellExecute = true,
                            Verb = action == DialogResult.Retry ? "print" : "open",
                            WindowStyle = action == DialogResult.Retry ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal
                        });
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(FindForm(), "Windows could not " + (action == DialogResult.Retry ? "print" : "open") + " this PDF. " + ex.Message,
                            "PDF document", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        static bool IsAudioVideoPath(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return new[] { ".mp4", ".m4v", ".webm", ".mov", ".avi", ".mkv", ".mpg", ".mpeg", ".m2v", ".wmv", ".asf", ".3gp", ".3gpp", ".3g2", ".ts", ".m2ts", ".ogv", ".flv", ".mp3", ".m4a", ".aac", ".wav", ".ogg", ".opus", ".flac", ".wma", ".mid", ".midi", ".aif", ".aiff", ".amr", ".ape", ".ac3", ".dts", ".ra", ".ram", ".mka", ".m3u", ".m3u8", ".pls" }.Contains(ext);
        }

        void ShowMediaActions(FetchResult r)
        {
            bool video = (r.MediaType ?? "").StartsWith("video/") || IsVideoPath(r.FinalUri.AbsolutePath);
            string kind = video ? "video" : "audio";
            string name = Path.GetFileName(r.FinalUri.LocalPath);
            if (string.IsNullOrWhiteSpace(name)) name = video ? "video" : "audio";
            if (string.IsNullOrEmpty(Path.GetExtension(name))) name += MediaExtension(r.MediaType);
            using (var dialog = new Form
            {
                Text = video ? "Video" : "Audio",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false,
                MaximizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(370, 144),
                Font = new Font("Segoe UI", 9f)
            })
            {
                dialog.Controls.Add(new Label { Text = "Would you like to play or download this " + kind + "?", AutoSize = true, Location = new Point(18, 16) });
                dialog.Controls.Add(new Label { Text = name, AutoEllipsis = true, Location = new Point(18, 43), Size = new Size(332, 20), ForeColor = Color.DimGray });
                var play = new Button { Text = "Play", Location = new Point(18, 88), Size = new Size(92, 32), DialogResult = DialogResult.Yes };
                var download = new Button { Text = "Download", Location = new Point(116, 88), Size = new Size(100, 32), DialogResult = DialogResult.No };
                var cancel = new Button { Text = "Cancel", Location = new Point(274, 88), Size = new Size(76, 32), DialogResult = DialogResult.Cancel };
                dialog.Controls.AddRange(new Control[] { play, download, cancel });
                dialog.AcceptButton = play; dialog.CancelButton = cancel;
                DialogResult action = dialog.ShowDialog(FindForm());
                if (action == DialogResult.No)
                {
                    using (var saveDialog = new SaveFileDialog { FileName = name, Filter = "Media files (*.*)|*.*", DefaultExt = Path.GetExtension(name).TrimStart('.') })
                        if (saveDialog.ShowDialog(FindForm()) == DialogResult.OK)
                        {
                            File.WriteAllBytes(saveDialog.FileName, r.Data);
                            SetStatus("Media saved");
                        }
                }
                else if (action == DialogResult.Yes)
                {
                    string path = Path.Combine(Path.GetTempPath(), "NativeBrowser-" + Guid.NewGuid().ToString("N") + "-" + name);
                    File.WriteAllBytes(path, r.Data);
                    try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" }); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(FindForm(), "Windows could not play this " + kind + ". " + ex.Message,
                            video ? "Video" : "Audio", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        static bool IsVideoPath(string path)
        {
            string ext = Path.GetExtension(path ?? "").ToLowerInvariant();
            return new[] { ".mp4", ".m4v", ".webm", ".mov", ".avi", ".mkv" }.Contains(ext);
        }

        static string MediaExtension(string mediaType)
        {
            switch ((mediaType ?? "").ToLowerInvariant())
            {
                case "video/mp4": return ".mp4";
                case "video/webm": return ".webm";
                case "video/quicktime": return ".mov";
                case "video/x-msvideo": return ".avi";
                case "video/x-matroska": return ".mkv";
                case "audio/mpeg": return ".mp3";
                case "audio/mp4": return ".m4a";
                case "audio/aac": return ".aac";
                case "audio/wav": case "audio/x-wav": return ".wav";
                case "audio/ogg": return ".ogg";
                case "audio/opus": return ".opus";
                case "audio/flac": return ".flac";
                case "audio/x-ms-wma": return ".wma";
                case "audio/midi": return ".mid";
                default: return "";
            }
        }

    }
}
