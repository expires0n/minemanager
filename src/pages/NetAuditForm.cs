using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class NetAuditForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly AeroCard _card;
        private readonly AeroSearchBox _search;
        private readonly AeroGridView _grid;
        private readonly Label _status;
        private readonly AeroButton _btnRefresh, _btnReset, _btnUndo, _btnHosts;
        private List<NetOverride> _all = new List<NetOverride>();
        private List<NetOverride> _view = new List<NetOverride>();
        private bool _busy;

        public NetAuditForm()
        {
            Text = L.T("Network override inspector");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(1100), Dpi.Scale(650));
            MinimumSize = new Size(Dpi.Scale(780), Dpi.Scale(460));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Network override inspector"),
                L.T("Hosts · proxies · DNS · NRPT"));

            _btnHosts = Ui.Outline(L.T("Open hosts"), 160);
            _btnHosts.Click += delegate { OpenHosts(); };
            _bar.AddButton(_btnHosts);
            _btnUndo = Ui.Outline(L.T("Undo last"), 132);
            _btnUndo.Click += delegate { UndoLast(); };
            _bar.AddButton(_btnUndo);
            _btnReset = Ui.Outline(L.T("Reset selected"), 112);
            _btnReset.Enabled = false;
            _btnReset.Click += delegate { ResetSelected(); };
            _bar.AddButton(_btnReset);
            _btnRefresh = Ui.Btn(L.T("Refresh"), 76);
            _btnRefresh.Click += delegate { LoadAudit(); };
            _bar.AddButton(_btnRefresh);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Bg;
            body.Padding = new Padding(12, 10, 12, 4);
            body.ColumnCount = 1;
            body.RowCount = 2;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.Scale(30)));
            Controls.Add(body);
            Controls.Add(_bar);

            _card = new AeroCard();
            _card.Caption = L.T("Detected overrides");
            _card.CaptionHint = L.T("loading…");
            _card.Dock = DockStyle.Fill;
            _card.Margin = new Padding(0);
            _card.Padding = new Padding(10, Dpi.Scale(68), 10, 10);
            body.Controls.Add(_card, 0, 0);

            _search = new AeroSearchBox(L.T("Search category, adapter or value..."));
            _search.AccessibleName = L.T("Search category, adapter or value...");
            _search.SetBounds(Dpi.Scale(12), Dpi.Scale(34), Dpi.Scale(330), Aero.FieldH);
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
            _grid.EmptyText = L.T("No network overrides found.");
            _grid.EmptyHint = L.T("Hosts, browser proxy, WinHTTP, DNS and NRPT are checked.");
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0);
            _grid.Columns.Add(Col(L.T("Category"), 80, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Scope"), 150, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Item"), 220, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Current value"), 320, DataGridViewAutoSizeColumnMode.Fill));
            _grid.Columns.Add(Col(L.T("State"), 120, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Risk"), 70, DataGridViewAutoSizeColumnMode.None));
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

            Shown += delegate { LoadAudit(); };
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

        private void LoadAudit()
        {
            if (_busy) return;
            _busy = true;
            _btnRefresh.Enabled = false;
            _status.Text = L.T("Reading hosts, proxy, DNS and NRPT settings…");
            _status.ForeColor = Theme.Dim;
            Task.Run(delegate
            {
                NetReport report = null;
                try { report = NetAudit.Scan(); }
                catch (Exception ex) { report = new NetReport(); report.Note = ex.Message; }
                Safe(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    _all = report.Items;
                    Filter();
                    string message = L.F("{0} network overrides", _all.Count);
                    if (report.Note.Length > 0) message += " · " + report.Note;
                    _status.Text = message;
                    _status.ForeColor = report.Note.Length > 0 ? Theme.Warn : Theme.Text;
                    UpdateButtons();
                });
            });
        }

        private void Filter()
        {
            string q = (_search.Box.Text ?? "").Trim();
            _view = new List<NetOverride>();
            for (int i = 0; i < _all.Count; i++)
            {
                NetOverride n = _all[i];
                if (q.Length > 0 &&
                    n.Category.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.Scope.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.Item.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    n.Current.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _view.Add(n);
            }
            _grid.Rows.Clear();
            for (int i = 0; i < _view.Count; i++)
            {
                NetOverride n = _view[i];
                _grid.Rows.Add(n.Category, n.Scope, n.Item, n.Current, n.State, AuditIo.RiskText(n.Risk));
            }
            _card.CaptionHint = L.F("{0} rows", _view.Count);
            UpdateButtons();
        }

        private NetOverride Selected()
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
            NetOverride n = Selected();
            bool idle = !_busy;
            _btnReset.Enabled = idle && n != null && n.Fixable;
            _btnUndo.Enabled = idle && AuditIo.ReadLines(
                Path.Combine(AuditIo.DataDir, "network-undo.tsv")).Length > 0;
        }

        private void ResetSelected()
        {
            NetOverride n = Selected();
            if (n == null || _busy) return;
            string msg = n.Item + "\n\n" + n.Detail + "\n\n" +
                L.T("The prior value is backed up and can be restored with Undo last.");
            if (!AeroDialog.Confirm(this, L.T("Reset network override"), msg, L.T("Reset"),
                L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _btnReset.Enabled = false;
            _status.Text = L.T("Resetting override…");
            Task.Run(delegate
            {
                string error, detail;
                bool ok = NetAudit.Reset(n, out error, out detail);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Reset failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Network override inspector"), error, "warn");
                        UpdateButtons();
                    }
                    else
                    {
                        _status.Text = detail;
                        _status.ForeColor = Theme.Text;
                        LoadAudit();
                    }
                });
            });
        }

        private void UndoLast()
        {
            if (_busy) return;
            if (!AeroDialog.Confirm(this, L.T("Undo last change"),
                L.T("Restore the last network override that was reset?"),
                L.T("Undo"), L.T("Cancel"), "info", false)) return;
            _busy = true;
            _btnUndo.Enabled = false;
            Task.Run(delegate
            {
                string message;
                bool ok = NetAudit.UndoLast(out message);
                Safe(delegate
                {
                    _busy = false;
                    _status.Text = message;
                    _status.ForeColor = ok ? Theme.Text : Theme.Warn;
                    if (!ok) AeroDialog.Info(this, L.T("Network override inspector"), message, "warn");
                    else LoadAudit();
                });
            });
        }

        private void OpenHosts()
        {
            try
            {
                string exe = Paths.Resolve("notepad.exe");
                if (exe == null || !File.Exists(exe))
                {
                    AeroDialog.Info(this, L.T("Network override inspector"),
                        L.T("Notepad could not be located."), "warn");
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo(exe, "\"" + NetAudit.HostsPath + "\"");
                psi.UseShellExecute = false;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                AeroDialog.Info(this, L.T("Network override inspector"), ex.Message, "warn");
            }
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
    }
}
