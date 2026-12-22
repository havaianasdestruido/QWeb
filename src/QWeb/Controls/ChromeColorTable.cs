using System.Drawing;
using System.Windows.Forms;

namespace QWeb.Controls
{
    internal sealed class ChromeColorTable : ProfessionalColorTable
    {
        readonly bool dark;
        public ChromeColorTable(bool dark) { this.dark = dark; }
        Color Surface { get { return dark ? Color.FromArgb(38, 38, 38) : SystemColors.Control; } }
        Color Hover { get { return dark ? Color.FromArgb(58, 58, 58) : SystemColors.Highlight; } }
        public override Color ToolStripDropDownBackground { get { return Surface; } }
        public override Color MenuStripGradientBegin { get { return Surface; } }
        public override Color MenuStripGradientEnd { get { return Surface; } }
        public override Color ToolStripGradientBegin { get { return Surface; } }
        public override Color ToolStripGradientMiddle { get { return Surface; } }
        public override Color ToolStripGradientEnd { get { return Surface; } }
        public override Color MenuBorder { get { return dark ? Color.FromArgb(70, 70, 70) : base.MenuBorder; } }
        public override Color MenuItemBorder { get { return dark ? Color.FromArgb(80, 80, 80) : base.MenuItemBorder; } }
        public override Color MenuItemSelected { get { return Hover; } }
        public override Color MenuItemSelectedGradientBegin { get { return Hover; } }
        public override Color MenuItemSelectedGradientEnd { get { return Hover; } }
        public override Color MenuItemPressedGradientBegin { get { return Hover; } }
        public override Color MenuItemPressedGradientMiddle { get { return Hover; } }
        public override Color MenuItemPressedGradientEnd { get { return Hover; } }
        public override Color SeparatorDark { get { return dark ? Color.FromArgb(70, 70, 70) : base.SeparatorDark; } }
        public override Color SeparatorLight { get { return dark ? Color.FromArgb(55, 55, 55) : base.SeparatorLight; } }
    }
}
