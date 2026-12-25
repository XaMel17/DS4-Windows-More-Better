using System;
using System.Drawing;
using System.Windows.Forms;

namespace MoreBetter
{
    sealed class TrayIcon : IDisposable
    {
        readonly NotifyIcon icon;
        readonly ToolStripMenuItem open, run, quit;
        readonly string name;
        bool explained;

        public TrayIcon(string name, Action onOpen, Action onToggle, Action onQuit)
        {
            this.name = name;
            var menu = new ContextMenuStrip();
            open = new ToolStripMenuItem("", null, (s, e) => onOpen());
            run = new ToolStripMenuItem("", null, (s, e) => onToggle());
            quit = new ToolStripMenuItem("", null, (s, e) => onQuit());
            menu.Items.AddRange(new ToolStripItem[] { open, run, new ToolStripSeparator(), quit });
            using (var s = GetType().Assembly.GetManifestResourceStream("app.ico"))
                icon = new NotifyIcon { Icon = new Icon(s, SystemInformation.SmallIconSize), Text = name, ContextMenuStrip = menu };
            icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) onOpen(); };
        }

        public void Show(bool running, bool explain)
        {
            icon.Visible = true;
            if (explained || !explain) return;
            explained = true;
            icon.ShowBalloonTip(4000, name, running ? L.T("The tool keeps running here. Click the icon to open it again.") : L.T("The tool is here. Click the icon to open it again."), ToolTipIcon.None);
        }

        public void Warn(string text) { if (icon.Visible) icon.ShowBalloonTip(8000, name, text, ToolTipIcon.Warning); }

        public void Hide() { icon.Visible = false; }

        public void Update(bool running, string status)
        {
            open.Text = L.T("Open");
            run.Text = running ? L.T("Stop") : L.T("Start");
            quit.Text = L.T("Quit");
            var text = L.T("{0}: {1}", name, status);
            icon.Text = text.Length > 63 ? text.Substring(0, 63) : text; // Windows refuses longer texts
        }

        public void Dispose() { icon.Visible = false; icon.Dispose(); }
    }
}
