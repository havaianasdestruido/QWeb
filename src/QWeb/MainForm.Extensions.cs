using QWeb.Browsing;
using QWeb.Extensions;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace QWeb
{
    partial class MainForm
    {
        ToolStripMenuItem CreateExtensionsMenu()
        {
            var menu = new ToolStripMenuItem("Extensions");
            menu.DropDownItems.Add("Manage extensions...", null, (s, e) => ShowExtensionManager());
            menu.DropDownItems.Add("Load extension (.zip)...", null, (s, e) => LoadExtensionZip());
            foreach (var runtime in ExtensionManager.Shared.Extensions.OrderBy(r => r.Manifest.Name))
            {
                var item = new ToolStripMenuItem(runtime.Manifest.Name)
                {
                    Checked = ExtensionManager.Shared.IsEnabled(runtime.Manifest.Id),
                    Enabled = runtime.Loaded
                };
                string id = runtime.Manifest.Id;
                item.Click += (s, e) =>
                {
                    bool next = !ExtensionManager.Shared.IsEnabled(id);
                    ExtensionManager.Shared.SetEnabled(id, next);
                    item.Checked = next;
                };
                menu.DropDownItems.Add(item);
            }
            return menu;
        }

        void LoadExtensionZip()
        {
            using (var dialog = new OpenFileDialog())
            {
                dialog.Filter = "QWeb extension (*.zip)|*.zip";
                dialog.Title = "Load Lua extension";
                if (dialog.ShowDialog() != DialogResult.OK) return;
                try
                {
                    if (ExtensionManager.Shared.InstallZip(dialog.FileName))
                        MessageBox.Show("Extension loaded.", "QWeb extensions", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    BrowserLog.Write("extension", "Could not install " + dialog.FileName, ex);
                    MessageBox.Show("Could not load extension: " + ex.Message, "QWeb extensions", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        void ShowExtensionManager()
        {
            using (var dialog = new Form())
            {
                dialog.Text = "QWeb Extensions";
                dialog.Size = new Size(540, 360);
                dialog.MinimumSize = new Size(440, 260);
                dialog.StartPosition = FormStartPosition.CenterParent;
                var list = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true };
                var panels = ExtensionManager.Shared.Extensions.OrderBy(r => r.Manifest.Name).ToArray();
                foreach (var runtime in panels)
                {
                    string perms = runtime.Manifest.DeclaredPermissions.Length == 0
                        ? "No API access" : string.Join(", ", runtime.Manifest.DeclaredPermissions);
                    list.Items.Add(runtime.Manifest.Name + " (" + runtime.Manifest.Id + ") - " + perms,
                        ExtensionManager.Shared.IsEnabled(runtime.Manifest.Id));
                }
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, Height = 42, Padding = new Padding(8) };
                var close = new Button { Text = "Close", DialogResult = DialogResult.OK, Width = 85 };
                var load = new Button { Text = "Load .zip...", Width = 100 };
                load.Click += (s, e) => { LoadExtensionZip(); };
                buttons.Controls.Add(close);
                buttons.Controls.Add(load);
                list.ItemCheck += (s, e) =>
                {
                    if (e.Index >= 0 && e.Index < panels.Length)
                        ExtensionManager.Shared.SetEnabled(panels[e.Index].Manifest.Id, e.NewValue == CheckState.Checked);
                };
                dialog.Controls.Add(list);
                dialog.Controls.Add(buttons);
                dialog.AcceptButton = close;
                dialog.ShowDialog(this);
            }
        }
    }
}
