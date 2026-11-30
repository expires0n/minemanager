using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace MineManager
{
    internal class StartupPage : UserControl
    {
        private AeroCommandBar _cmd;
        private Panel _host;
        private AeroCard _card;
        private AeroGridView _grid;
        private List<StartupEntry> _items = new List<StartupEntry>();

        public StartupPage()
        {
            BackColor = Theme.Bg;
            Dock = DockStyle.Fill;

            _cmd = new AeroCommandBar();
            _cmd.Dock = DockStyle.Top;
            _cmd.SetTitle(L.T("Startup"), L.T("Programs that start with Windows"));

            _host = new Panel();
            _host.Dock = DockStyle.Fill;
            _host.BackColor = Theme.Bg;

            _card = new AeroCard();
            _card.Caption = L.T("Startup entries");
            _card.CaptionHint = L.T("Managed through Windows StartupApproved · reversible");

            _grid = new AeroGridView();
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.EmptyText = L.T("No startup entries found.");
            _grid.EmptyHint = L.T("Programs can add entries while the app is open; Refresh to rescan.");
            _grid.AccessibleName = L.T("Startup entries");
            _grid.Columns.Add(Column(L.T("Status"), 90, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Column(L.T("Name"), 190, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Column(L.T("Command"), 300, DataGridViewAutoSizeColumnMode.Fill));
            _grid.Columns.Add(Column(L.T("Source"), 150, DataGridViewAutoSizeColumnMode.None));
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0) Toggle(!SelectedEntry().Enabled);
            };
            _grid.SelectionChanged += delegate { UpdateButtons(); };

            _card.Controls.Add(_grid);
            _host.Controls.Add(_card);

            Controls.Add(_host);
            Controls.Add(_cmd);

            AeroButton refresh = new AeroButton(L.T("Refresh"));
            refresh.Click += delegate { RefreshList(); };
            AeroButton enable = new AeroButton(L.T("Enable"));
            enable.Click += delegate { Toggle(true); };
            AeroButton disable = new AeroButton(L.T("Disable"));
            disable.Click += delegate { Toggle(false); };
            AeroButton shell = new AeroButton(L.T("Shell extensions"));
            shell.Click += delegate { ShowShellExtensions(); };
            AeroButton services = new AeroButton(L.T("Services"));
            services.Click += delegate { ShowServices(); };
            refresh.Tag = "refresh";
            enable.Tag = "enable";
            disable.Tag = "disable";
            _cmd.AddButton(disable);
            _cmd.AddButton(enable);
            _cmd.AddButton(shell);
            _cmd.AddButton(services);
            _cmd.AddButton(refresh);

            _host.Resize += delegate { LayoutPage(); };
            LayoutPage();
            RefreshList();
        }

        private void ShowServices()
        {
            using (ServicesForm d = new ServicesForm())
                d.ShowDialog(FindForm());
        }

        private void ShowShellExtensions()
        {
            using (ShellExtForm d = new ShellExtForm())
                d.ShowDialog(FindForm());
        }

        private static DataGridViewTextBoxColumn Column(string name, int width, DataGridViewAutoSizeColumnMode mode)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.HeaderText = name;
            c.Name = name;
            c.Width = width;
            c.MinimumWidth = 60;
            c.AutoSizeMode = mode;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        public void OnShown() { RefreshList(); }

        private void LayoutPage()
        {
            if (_card == null || _grid == null || _host == null) return;
            int w = _host.ClientSize.Width;
            int h = _host.ClientSize.Height;
            if (w < 240 || h < 160) return;
            _card.SetBounds(0, 6, w, Math.Max(120, h - 12));
            int pad = 10;
            _grid.SetBounds(pad, 32, Math.Max(80, _card.Width - pad * 2),
                Math.Max(60, _card.Height - 42));
        }

        private void RefreshList()
        {
            int keep = -1;
            try { if (_grid.CurrentRow != null) keep = _grid.CurrentRow.Index; }
            catch { }
            _items = StartupScanner.Scan();
            _grid.Rows.Clear();
            for (int i = 0; i < _items.Count; i++)
            {
                StartupEntry e = _items[i];
                _grid.Rows.Add(L.T(e.Enabled ? "Enabled" : "Disabled"), e.Name, e.Command, e.Source);
            }
            if (_items.Count == 0) _card.CaptionHint = L.T("No entries found");
            else _card.CaptionHint = L.F("{0} entries · StartupApproved · reversible", _items.Count);
            if (keep >= 0 && keep < _grid.Rows.Count) _grid.CurrentCell = _grid.Rows[keep].Cells[0];
            UpdateButtons();
        }

        private StartupEntry SelectedEntry()
        {
            try
            {
                if (_grid.CurrentRow == null) return null;
                int i = _grid.CurrentRow.Index;
                return i >= 0 && i < _items.Count ? _items[i] : null;
            }
            catch { return null; }
        }

        private void UpdateButtons()
        {
            bool has = SelectedEntry() != null;
            for (int i = 0; i < _cmd.Controls.Count; i++)
            {
                AeroButton b = _cmd.Controls[i] as AeroButton;
                if (b == null || b.Tag == null) continue;
                string tag = b.Tag as string;
                if (tag == "enable" || tag == "disable") b.Enabled = has;
            }
        }

        private void Toggle(bool enabled)
        {
            StartupEntry e = SelectedEntry();
            if (e == null)
            {
                AeroDialog.Info(FindForm(), L.T("Startup"), L.T("Select a startup entry first."), "info");
                return;
            }
            if (e.Enabled == enabled) return;
            string title = L.T(enabled ? "Enable startup entry" : "Disable startup entry");
            string message = L.F(enabled
                ? "Enable {0} at the next sign-in?"
                : "Disable {0} at the next sign-in? The entry stays in place and can be enabled again.", e.Name);
            if (!AeroDialog.Confirm(FindForm(), title, message, L.T(enabled ? "Enable" : "Disable"),
                L.T("Cancel"), "question", false)) return;
            string error;
            if (StartupScanner.SetEnabled(e, enabled, out error))
            {
                RefreshList();
                AeroDialog.Info(FindForm(), L.T("Startup"),
                    L.T("Startup setting changed. Sign out or restart to take effect."), "info");
            }
            else
            {
                AeroDialog.Info(FindForm(), L.T("Startup"), error, "error");
            }
        }
    }
}
