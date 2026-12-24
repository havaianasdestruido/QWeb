using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace QWeb.Controls
{
    public sealed class NativeTextRunEventArgs : EventArgs
    {
        public int RunIndex { get; private set; }
        internal NativeTextRunEventArgs(int runIndex) { RunIndex = runIndex; }
    }

    /// <summary>Draws many text fragments through one child window and a batched native GDI call.</summary>
    public sealed class NativeTextLayer : Control
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct NativeRun
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string Text;
            public IntPtr Font;
            public int Color, X, Y, Width, Height, Underline, Strike, SelectedStart, SelectedLength;
        }

        sealed class Run
        {
            public string Text;
            public Font Font;
            public Color Color;
            public bool Underline, Strike;
            public Rectangle Bounds;
            public int SelectedStart = -1, SelectedEnd = -1;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        delegate void DrawTextRunsDelegate(IntPtr dc, [In] NativeRun[] runs, int count);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr handle);

        static bool nativeUnavailable;
        static DrawTextRunsDelegate drawTextRuns;
        static IntPtr nativeModule;
        readonly List<Run> runs = new List<Run>();
        readonly Dictionary<Font, IntPtr> fontHandles = new Dictionary<Font, IntPtr>();
        int activeRun = -1, selectedRun = -1, selectionAnchor = -1, selectionEnd = -1;
        bool selecting;

        public event EventHandler<NativeTextRunEventArgs> RunClicked;
        public event EventHandler<NativeTextRunEventArgs> RunHovered;

        public NativeTextLayer()
        {
            AutoSize = false;
            TabStop = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.IBeam;
        }

        public static bool NativeBackendAvailable { get { return EnsureNativeBackend(); } }
        public int RunCount { get { return runs.Count; } }
        public Rectangle GetRunBounds(int index) { return index >= 0 && index < runs.Count ? runs[index].Bounds : Rectangle.Empty; }
        public string SelectedText
        {
            get
            {
                if (selectedRun < 0 || selectedRun >= runs.Count) return "";
                Run run = runs[selectedRun];
                if (run.SelectedStart == run.SelectedEnd) return "";
                int start = Math.Min(run.SelectedStart, run.SelectedEnd);
                int length = Math.Abs(run.SelectedEnd - run.SelectedStart);
                return start >= 0 && start < run.Text.Length ? run.Text.Substring(start, Math.Min(length, run.Text.Length - start)) : "";
            }
        }

        public int AddRun(string text, Font font, Color color, bool underline, bool strike, Rectangle bounds)
        {
            runs.Add(new Run
            {
                Text = text ?? "",
                Font = font,
                Color = color,
                Underline = underline,
                Strike = strike,
                Bounds = bounds
            });
            Invalidate(bounds);
            return runs.Count - 1;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (runs.Count == 0) return;
            if (EnsureNativeBackend())
            {
                var native = new NativeRun[runs.Count];
                for (int i = 0; i < runs.Count; i++)
                {
                    Run run = runs[i];
                    if (!fontHandles.TryGetValue(run.Font, out IntPtr fontHandle))
                        fontHandles[run.Font] = fontHandle = run.Font.ToHfont();
                    int start = run.SelectedStart < 0 || run.SelectedStart == run.SelectedEnd ? -1 : Math.Min(run.SelectedStart, run.SelectedEnd);
                    native[i] = new NativeRun
                    {
                        Text = run.Text,
                        Font = fontHandle,
                        Color = run.Color.ToArgb(),
                        X = run.Bounds.X,
                        Y = run.Bounds.Y,
                        Width = run.Bounds.Width,
                        Height = run.Bounds.Height,
                        Underline = run.Underline ? 1 : 0,
                        Strike = run.Strike ? 1 : 0,
                        SelectedStart = start,
                        SelectedLength = start < 0 ? 0 : Math.Abs(run.SelectedEnd - run.SelectedStart)
                    };
                }
                IntPtr dc = e.Graphics.GetHdc();
                try { drawTextRuns(dc, native, native.Length); }
                finally { e.Graphics.ReleaseHdc(dc); }
                return;
            }
            PaintManagedFallback(e.Graphics);
        }

        static bool EnsureNativeBackend()
        {
            if (drawTextRuns != null) return true;
            if (nativeUnavailable) return false;
            string suffix = IntPtr.Size == 4 ? "x86" : "x64";
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "QWeb.NativeRender." + suffix + ".dll");
            nativeModule = LoadLibrary(path);
            if (nativeModule == IntPtr.Zero)
            {
                nativeUnavailable = true;
                return false;
            }
            IntPtr address = GetProcAddress(nativeModule, "QWebDrawTextRuns");
            if (address == IntPtr.Zero)
            {
                nativeUnavailable = true;
                return false;
            }
            drawTextRuns = (DrawTextRunsDelegate)Marshal.GetDelegateForFunctionPointer(address, typeof(DrawTextRunsDelegate));
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (IntPtr font in fontHandles.Values) if (font != IntPtr.Zero) DeleteObject(font);
                fontHandles.Clear();
            }
            base.Dispose(disposing);
        }

        void PaintManagedFallback(Graphics graphics)
        {
            foreach (Run run in runs)
            {
                TextRenderer.DrawText(graphics, run.Text, run.Font, run.Bounds.Location, run.Color, HtmlLabel.Flags);
                if (run.SelectedStart < 0 || run.SelectedStart == run.SelectedEnd) continue;
                int start = Math.Min(run.SelectedStart, run.SelectedEnd);
                int length = Math.Abs(run.SelectedEnd - run.SelectedStart);
                int left = TextRenderer.MeasureText(run.Text.Substring(0, start), run.Font, Size.Empty, HtmlLabel.Flags).Width;
                string selected = run.Text.Substring(start, Math.Min(length, run.Text.Length - start));
                int width = TextRenderer.MeasureText(selected, run.Font, Size.Empty, HtmlLabel.Flags).Width;
                var rect = new Rectangle(run.Bounds.X + left, run.Bounds.Y, Math.Max(1, width), Math.Max(run.Font.Height, run.Bounds.Height));
                using (var brush = new SolidBrush(SystemColors.Highlight)) graphics.FillRectangle(brush, rect);
                TextRenderer.DrawText(graphics, selected, run.Font, rect.Location, SystemColors.HighlightText, HtmlLabel.Flags);
            }
        }

        int HitTest(Point point)
        {
            for (int i = runs.Count - 1; i >= 0; i--) if (runs[i].Bounds.Contains(point)) return i;
            return -1;
        }

        static int IndexAt(Run run, int x)
        {
            x -= run.Bounds.Left;
            if (x <= 0) return 0;
            for (int i = 1; i <= run.Text.Length; i++)
            {
                int width = TextRenderer.MeasureText(run.Text.Substring(0, i), run.Font, Size.Empty, HtmlLabel.Flags).Width;
                if (x < width) return i - (x < width - 1 ? 1 : 0);
            }
            return run.Text.Length;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                activeRun = HitTest(e.Location);
                if (activeRun >= 0)
                {
                    selectedRun = activeRun;
                    selectionAnchor = selectionEnd = IndexAt(runs[activeRun], e.X);
                    runs[activeRun].SelectedStart = selectionAnchor;
                    runs[activeRun].SelectedEnd = selectionEnd;
                    selecting = true;
                    Capture = true;
                    Invalidate(runs[activeRun].Bounds);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (selecting && activeRun >= 0 && (Control.MouseButtons & MouseButtons.Left) != 0)
            {
                selectionEnd = IndexAt(runs[activeRun], e.X);
                runs[activeRun].SelectedEnd = selectionEnd;
                Invalidate(runs[activeRun].Bounds);
            }
            else
            {
                int hit = HitTest(e.Location);
                if (hit != activeRun)
                {
                    activeRun = hit;
                    Cursor = hit < 0 ? Cursors.Default : Cursors.IBeam;
                    RunHovered?.Invoke(this, new NativeTextRunEventArgs(hit));
                }
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                selecting = false;
                Capture = false;
                bool dragged = selectionAnchor != selectionEnd;
                int hit = HitTest(e.Location);
                if (!dragged && hit >= 0) RunClicked?.Invoke(this, new NativeTextRunEventArgs(hit));
            }
            base.OnMouseUp(e);
        }
    }
}
