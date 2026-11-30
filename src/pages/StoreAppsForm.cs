using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class StoreAppsForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly AeroCard _card;
        private readonly AeroGridView _grid;
        private readonly Label _status;
        private readonly AeroButton _btnRefresh, _btnRemove, _btnOpen;
        private List<StoreApp> _apps = new List<StoreApp>();
        private bool _busy;

        public StoreAppsForm()
        {
            Text = L.T("Store apps");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(980), Dpi.Scale(600));
            MinimumSize = new Size(Dpi.Scale(680), Dpi.Scale(420));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Store apps"), L.T("Current user · Appx / MSIX"));

            _btnOpen = Ui.Outline(L.T("Open location"), 108);
            _btnOpen.Enabled = false;
            _btnOpen.Click += delegate { OpenSelected(); };
            _bar.AddButton(_btnOpen);
            _btnRemove = Ui.Outline(L.T("Remove"), 78);
            _btnRemove.Enabled = false;
            _btnRemove.Click += delegate { RemoveSelected(); };
            _bar.AddButton(_btnRemove);
            _btnRefresh = Ui.Btn(L.T("Refresh"), 76);
            _btnRefresh.Click += delegate { LoadApps(); };
            _bar.AddButton(_btnRefresh);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Bg;
            body.Padding = new Padding(12, 10, 12, 4);
            body.ColumnCount = 1;
            body.RowCount = 2;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.Scale(28)));
            Controls.Add(body);
            Controls.Add(_bar);

            _card = new AeroCard();
            _card.Caption = L.T("Installed Store apps");
            _card.CaptionHint = L.T("loading…");
            _card.Dock = DockStyle.Fill;
            _card.Margin = new Padding(0);
            body.Controls.Add(_card, 0, 0);

            _grid = new AeroGridView();
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.EmptyText = L.T("No Store apps found.");
            _grid.EmptyHint = L.T("Refresh to query the current user's packages.");
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(10, 32, 10, 10);
            _grid.Columns.Add(Col(L.T("Name"), 250, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Version"), 120, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Publisher"), 240, DataGridViewAutoSizeColumnMode.Fill));
            _grid.Columns.Add(Col(L.T("Install location"), 300, DataGridViewAutoSizeColumnMode.None));
            _grid.SelectionChanged += delegate { UpdateButtons(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            { if (e.RowIndex >= 0) OpenSelected(); };
            _card.Controls.Add(_grid);

            Panel foot = new Panel();
            foot.Dock = DockStyle.Fill;
            foot.Margin = new Padding(0);
            foot.BackColor = Theme.Bg;
            body.Controls.Add(foot, 0, 1);
            _status = Ui.Lbl(L.T("Ready"), Aero.Small, Theme.Dim);
            _status.AutoSize = false;
            _status.Dock = DockStyle.Fill;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            foot.Controls.Add(_status);

            Shown += delegate { LoadApps(); };
        }

        private static DataGridViewTextBoxColumn Col(string text, int width, DataGridViewAutoSizeColumnMode mode)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.HeaderText = text;
            c.Width = width;
            c.MinimumWidth = 60;
            c.AutoSizeMode = mode;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        private void LoadApps()
        {
            if (_busy) return;
            _busy = true;
            _btnRefresh.Enabled = false;
            _btnRemove.Enabled = false;
            _status.Text = L.T("Loading Store apps…");
            _status.ForeColor = Theme.Dim;
            Task.Run(delegate
            {
                string error;
                List<StoreApp> list = StoreApps.List(out error);
                Safe(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    if (error.Length > 0)
                    {
                        _status.Text = L.F("Could not read Store apps: {0}", error);
                        _status.ForeColor = Theme.Warn;
                    }
                    else
                    {
                        _apps = list;
                        Populate();
                        _status.Text = L.F("{0} Store apps", list.Count);
                        _status.ForeColor = Theme.Text;
                    }
                    UpdateButtons();
                });
            });
        }

        private void Safe(Action a)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(a);
            }
            catch { }
        }

        private void Populate()
        {
            _grid.Rows.Clear();
            for (int i = 0; i < _apps.Count; i++)
            {
                StoreApp a = _apps[i];
                _grid.Rows.Add(a.Name, a.Version, a.Publisher, a.Location);
            }
            _card.CaptionHint = L.F("{0} packages", _apps.Count);
        }

        private StoreApp SelectedApp()
        {
            try
            {
                if (_grid.CurrentRow == null) return null;
                int i = _grid.CurrentRow.Index;
                return i >= 0 && i < _apps.Count ? _apps[i] : null;
            }
            catch { return null; }
        }

        private void UpdateButtons()
        {
            bool has = SelectedApp() != null && !_busy;
            _btnOpen.Enabled = has;
            _btnRemove.Enabled = has;
        }

        private void OpenSelected()
        {
            StoreApp a = SelectedApp();
            if (a == null || string.IsNullOrEmpty(a.Location) || !Directory.Exists(a.Location)) return;
            try
            {
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                ProcessStartInfo psi = new ProcessStartInfo(explorer, "\"" + a.Location + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { AeroDialog.Info(this, L.T("Store apps"), ex.Message, "warn"); }
        }

        private void RemoveSelected()
        {
            StoreApp a = SelectedApp();
            if (a == null) return;
            string msg = L.F("Remove {0} for this user? The app and its local data can be reinstalled from the Store.", a.Name);
            if (!AeroDialog.Confirm(this, L.T("Remove Store app"), msg, L.T("Remove"), L.T("Cancel"),
                "warn", true)) return;
            _busy = true;
            _btnRemove.Enabled = false;
            _status.Text = L.F("Removing {0}…", a.Name);
            Task.Run(delegate
            {
                string error;
                bool ok = StoreApps.Remove(a, out error);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Remove failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Store apps"), error, "warn");
                        UpdateButtons();
                    }
                    else
                    {
                        LoadApps();
                    }
                });
            });
        }
    }
}
