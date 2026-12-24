path = 'src/QWeb/MainForm.cs'
text = open(path, 'r', encoding='utf-8-sig').read()
old = '''        void ShowBrowserMenu()
        {
            var menu = browserMenu;
            ClearMenu(menu);'''
new = r'''        void LoadBackgroundSettings()
        {
            try
            {
                if (!File.Exists(BackgroundFile)) return;
                foreach (string line in File.ReadAllLines(BackgroundFile))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    if (key == "runInBackground") runInBackground = value == "1";
                    else if (key == "checkMinutes") { int m; if (int.TryParse(value, out m)) notificationCheckMinutes = m; }
                }
            }
            catch (IOException) { }
        }

        void SaveBackgroundSettings()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(BackgroundFile));
                File.WriteAllLines(BackgroundFile, new[] { "runInBackground=" + (runInBackground ? "1" : "0"), "checkMinutes=" + notificationCheckMinutes });
            }
            catch (IOException) { }
        }

        void SetupTray()
        {
            tray.Icon = Icon;
            tray.Text = "QWeb";
            tray.Visible = false;
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open QWeb", null, (s, e) => RestoreFromTray());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => ExitFromTray());
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => RestoreFromTray();
            tray.BalloonTipClicked += (s, e) => RestoreFromTray();
        }

        void RestoreFromTray()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
            Activate();
        }

        void ExitFromTray()
        {
            exiting = true;
            tray.Visible = false;
            Close();
        }

        void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (exiting || !runInBackground || e.CloseReason == CloseReason.WindowsShutDown) return;
            e.Cancel = true;
            tray.Visible = true;
            ShowInTaskbar = false;
            Hide();
        }

        void ApplyBackgroundSettings(bool save)
        {
            notificationPollTimer.Stop();
            if (notificationCheckMinutes > 0)
            {
                notificationPollTimer.Interval = Math.Max(1, notificationCheckMinutes) * 60 * 1000;
                notificationPollTimer.Start();
            }
            if (!Visible && runInBackground) tray.Visible = true;
            if (save) SaveBackgroundSettings();
        }

        void PollNotificationChecks()
        {
            if (notificationCheckMinutes <= 0) return;
            foreach (var v in views.ToArray())
            {
                try { v.PollNotifications(); }
                catch (Exception ex) { BrowserLog.Write("notification", "Poll failed", ex); }
            }
        }

        string HandleNotificationPermissionRequest(string origin)
        {
            if (InvokeRequired) return (string)Invoke(new Func<string, string>(() => HandleNotificationPermissionRequest(origin)));
            string current = NotificationPermissionStore.Get(origin);
            if (current != "default") return current;
            var result = MessageBox.Show(this,
                "Allow " + origin + " to show desktop notifications?",
                "Website Notification", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            string decision = result == DialogResult.Yes ? "granted" : "denied";
            try { NotificationPermissionStore.Set(origin, decision); }
            catch (Exception ex) { BrowserLog.Write("notification", "Could not save permission", ex); }
            return decision;
        }

        void ShowBrowserMenu()
        {
            var menu = browserMenu;
            ClearMenu(menu);'''
assert old in text, 'not found'
open(path, 'w', encoding='utf-8').write(text.replace(old, new))
print('ok')
