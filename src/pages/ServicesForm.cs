using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class ServicesForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly AeroCard _card;
        private readonly AeroSearchBox _search;
        private readonly AeroGridView _grid;
        private readonly Label _status;
        private readonly AeroButton _btnRefresh, _btnStart, _btnStop, _btnMode, _btnUndo;
        private List<ServiceInfo> _all = new List<ServiceInfo>();
        private List<ServiceInfo> _view = new List<ServiceInfo>();
        private bool _busy;

        public ServicesForm()
        {
            Text = L.T("Services");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(1040), Dpi.Scale(640));
            MinimumSize = new Size(Dpi.Scale(720), Dpi.Scale(440));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Services"), L.T("Windows services · startup type and state"));
            _btnUndo = Ui.Outline(L.T("Undo changes"), 108);
            _btnUndo.Click += delegate { UndoChanges(); };
            _bar.AddButton(_btnUndo);
            _btnMode = Ui.Outline(L.T("Startup type"), 108);
            _btnMode.Click += delegate { ShowModes(); };
            _bar.AddButton(_btnMode);
            _btnStop = Ui.Outline(L.T("Stop"), 72);
            _btnStop.Click += delegate { Control(false); };
            _bar.AddButton(_btnStop);
            _btnStart = Ui.Outline(L.T("Start"), 72);
            _btnStart.Click += delegate { Control(true); };
            _bar.AddButton(_btnStart);
            _btnRefresh = Ui.Btn(L.T("Refresh"), 76);
            _btnRefresh.Click += delegate { LoadServices(); };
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
            _card.Caption = L.T("Installed services");
            _card.CaptionHint = L.T("loading…");
            _card.Dock = DockStyle.Fill;
            _card.Margin = new Padding(0);
            _card.Padding = new Padding(10, Dpi.Scale(68), 10, 10);
            body.Controls.Add(_card, 0, 0);

            _search = new AeroSearchBox(L.T("Search services..."));
            _search.AccessibleName = L.T("Search services...");
            _search.SetBounds(Dpi.Scale(12), Dpi.Scale(34), Dpi.Scale(260), Aero.FieldH);
            _search.Box.TextChanged += delegate { Filter(); };
            _card.Controls.Add(_search);
            _search.BringToFront();

            _grid = new AeroGridView();
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.EmptyText = L.T("No services found.");
            _grid.EmptyHint = L.T("Refresh to query the service database.");
            _grid.AccessibleName = L.T("Installed services");
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(10, 8, 10, 10);
            _grid.Columns.Add(Col(L.T("Display name"), 340, DataGridViewAutoSizeColumnMode.Fill));
            _grid.Columns.Add(Col(L.T("Service name"), 180, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Status"), 100, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Startup"), 110, DataGridViewAutoSizeColumnMode.None));
            _grid.SelectionChanged += delegate { UpdateButtons(); };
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

            Shown += delegate { LoadServices(); };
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

        private void LoadServices()
        {
            if (_busy) return;
            _busy = true;
            _btnRefresh.Enabled = false;
            _status.Text = L.T("Loading services…");
            Task.Run(delegate
            {
                string error;
                List<ServiceInfo> list = Services.List(out error);
                Safe(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    if (error.Length > 0)
                    {
                        _status.Text = L.F("Could not read services: {0}", error);
                        _status.ForeColor = Theme.Warn;
                    }
                    else
                    {
                        _all = list;
                        Filter();
                        _status.Text = L.F("{0} services", list.Count);
                        _status.ForeColor = Theme.Text;
                    }
                    UpdateButtons();
                });
            });
        }

        private void Filter()
        {
            string q = _search.Box.Text.Trim();
            _view = new List<ServiceInfo>();
            for (int i = 0; i < _all.Count; i++)
            {
                ServiceInfo s = _all[i];
                if (q.Length == 0 || s.DisplayName.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                    s.Name.IndexOf(q, StringComparison.CurrentCultureIgnoreCase) >= 0)
                    _view.Add(s);
            }
            _grid.Rows.Clear();
            for (int i = 0; i < _view.Count; i++)
            {
                ServiceInfo s = _view[i];
                _grid.Rows.Add(s.DisplayName, s.Name, s.State, s.StartMode);
            }
            _card.CaptionHint = L.F("{0} shown", _view.Count);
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

        private ServiceInfo Selected()
        {
            try
            {
                if (_grid.CurrentRow == null) return null;
                int i = _grid.CurrentRow.Index;
                return i >= 0 && i < _view.Count ? _view[i] : null;
            }
            catch { return null; }
        }

        private void UpdateButtons()
        {
            ServiceInfo s = Selected();
            bool has = s != null && !_busy;
            _btnStart.Enabled = has && !s.Running;
            _btnStop.Enabled = has && s.Running;
            _btnMode.Enabled = has;
            _btnUndo.Enabled = has && System.IO.File.Exists(UndoFile());
        }

        private string UndoFile()
        {
            return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MineManager", "service-undo.tsv");
        }

        private void ShowModes()
        {
            ServiceInfo s = Selected();
            if (s == null) return;
            if (Services.IsProtected(s.Name))
            {
                AeroDialog.Info(this, L.T("Services"), L.T("This is a protected Windows service and cannot be changed here."), "warn");
                return;
            }
            ContextMenuStrip m = new ContextMenuStrip();
            m.ShowImageMargin = false;
            m.Items.Add(L.T("Automatic"), null, delegate { ChangeMode(s, "Auto"); });
            m.Items.Add(L.T("Manual"), null, delegate { ChangeMode(s, "Manual"); });
            m.Items.Add(L.T("Disabled"), null, delegate { ChangeMode(s, "Disabled"); });
            m.Closed += delegate { m.Dispose(); };
            m.Show(_btnMode, new Point(0, _btnMode.Height));
        }

        private void ChangeMode(ServiceInfo s, string mode)
        {
            if (!AeroDialog.Confirm(this, L.T("Change startup type"),
                L.F("Set {0} to {1}?", s.DisplayName, mode), L.T("Change"), L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _status.Text = L.T("Applying change…");
            Task.Run(delegate
            {
                string error;
                bool ok = Services.SetStartMode(s, mode, out error);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Change failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Services"), error, "warn");
                        UpdateButtons();
                    }
                    else LoadServices();
                });
            });
        }

        private void Control(bool start)
        {
            ServiceInfo s = Selected();
            if (s == null) return;
            if (!AeroDialog.Confirm(this, start ? L.T("Start service") : L.T("Stop service"),
                L.F("{0} {1}?", start ? L.T("Start") : L.T("Stop"), s.DisplayName),
                start ? L.T("Start") : L.T("Stop"), L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _status.Text = start ? L.T("Starting service…") : L.T("Stopping service…");
            Task.Run(delegate
            {
                string error;
                bool ok = Services.Control(s, start, out error);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Change failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Services"), error, "warn");
                        UpdateButtons();
                    }
                    else LoadServices();
                });
            });
        }

        private void UndoChanges()
        {
            if (!AeroDialog.Confirm(this, L.T("Undo service changes"),
                L.T("Restore the startup type recorded for services changed by MineManager?"),
                L.T("Restore"), L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _status.Text = L.T("Restoring service startup types…");
            Task.Run(delegate
            {
                string error;
                int n = Services.UndoAll(out error);
                Safe(delegate
                {
                    _busy = false;
                    _status.Text = L.F("Restored {0} service(s).", n);
                    _status.ForeColor = error.Length > 0 ? Theme.Warn : Theme.Text;
                    LoadServices();
                });
            });
        }
    }
}
