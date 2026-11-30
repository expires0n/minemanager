using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class BrowserAuditForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly AeroCard _card;
        private readonly AeroSearchBox _search;
        private readonly AeroToggle _onlyRisky;
        private readonly AeroGridView _grid;
        private readonly Label _status;
        private readonly AeroButton _btnRefresh, _btnRemove, _btnUndo, _btnOpen;
        private List<BrowserExtension> _all = new List<BrowserExtension>();
        private List<BrowserExtension> _view = new List<BrowserExtension>();
        private bool _busy;

        public BrowserAuditForm()
        {
            Text = L.T("Browser extension audit");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(1120), Dpi.Scale(680));
            MinimumSize = new Size(Dpi.Scale(780), Dpi.Scale(480));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Browser extension audit"), L.T("Chrome/Edge policies · installed extensions"));

            _btnOpen = Ui.Outline(L.T("Open folder"), 104);
            _btnOpen.Enabled = false;
            _btnOpen.Click += delegate { OpenSelected(); };
            _bar.AddButton(_btnOpen);
            _btnUndo = Ui.Outline(L.T("Undo last"), 132);
            _btnUndo.Click += delegate { UndoLast(); };
            _bar.AddButton(_btnUndo);
            _btnRemove = Ui.Outline(L.T("Remove policy"), 112);
            _btnRemove.Enabled = false;
            _btnRemove.Click += delegate { RemoveSelected(); };
            _bar.AddButton(_btnRemove);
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
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.Scale(28)));
            Controls.Add(body);
            Controls.Add(_bar);

            _card = new AeroCard();
            _card.Caption = L.T("Extensions and policies");
            _card.CaptionHint = L.T("loading…");
            _card.Dock = DockStyle.Fill;
            _card.Margin = new Padding(0);
            _card.Padding = new Padding(10, Dpi.Scale(68), 10, 10);
            body.Controls.Add(_card, 0, 0);

            _search = new AeroSearchBox(L.T("Search name, ID or profile..."));
            _search.AccessibleName = L.T("Search name, ID or profile...");
            _search.SetBounds(Dpi.Scale(12), Dpi.Scale(34), Dpi.Scale(300), Aero.FieldH);
            _search.Box.TextChanged += delegate { Filter(); };
            _card.Controls.Add(_search);
            _search.BringToFront();

            _onlyRisky = new AeroToggle(L.T("Only flagged"));
            _onlyRisky.SetBounds(Dpi.Scale(324), Dpi.Scale(31), Dpi.Scale(150), Dpi.Scale(26));
            _onlyRisky.BackColor = Theme.Surface;
            _onlyRisky.CheckedChanged += delegate { Filter(); };
            _card.Controls.Add(_onlyRisky);
            _onlyRisky.BringToFront();

            _grid = new AeroGridView();
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.EmptyText = L.T("No browser extensions found.");
            _grid.EmptyHint = L.T("Chrome and Edge profiles are read from the current user.");
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0);
            _grid.Columns.Add(Col(L.T("Browser"), 70, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Profile"), 110, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Name"), 220, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("ID"), 200, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Version"), 90, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Source"), 100, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Flags"), 330, DataGridViewAutoSizeColumnMode.Fill));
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
            _status.Text = L.T("Reading browser extensions and policies…");
            _status.ForeColor = Theme.Dim;
            Task.Run(delegate
            {
                BrowserReport report = null;
                string error = "";
                try { report = BrowserAudit.Scan(out error); }
                catch (Exception ex) { error = ex.Message; }
                Safe(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    if (report == null)
                    {
                        _status.Text = L.F("Could not read browser extensions: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        UpdateButtons();
                        return;
                    }
                    _all = report.Extensions;
                    Filter();
                    string message = L.F("{0} extensions and policies", _all.Count);
                    if (report.DomainJoined) message += " · " + L.T("domain-joined PC");
                    if (error.Length > 0) message += " · " + error;
                    _status.Text = message;
                    _status.ForeColor = error.Length > 0 ? Theme.Warn : Theme.Text;
                    UpdateButtons();
                });
            });
        }

        private void Filter()
        {
            string q = (_search.Box.Text ?? "").Trim();
            bool risky = _onlyRisky.Checked;
            _view = new List<BrowserExtension>();
            for (int i = 0; i < _all.Count; i++)
            {
                BrowserExtension e = _all[i];
                if (risky && e.Risk == "info") continue;
                if (q.Length > 0 &&
                    e.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Browser.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Profile.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Flags.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _view.Add(e);
            }
            _grid.Rows.Clear();
            for (int i = 0; i < _view.Count; i++)
            {
                BrowserExtension e = _view[i];
                _grid.Rows.Add(e.Browser, e.Profile, e.Name, e.Id, e.Version, e.Source, e.Flags);
            }
            _card.CaptionHint = L.F("{0} rows", _view.Count);
            UpdateButtons();
        }

        private BrowserExtension Selected()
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
            BrowserExtension e = Selected();
            bool idle = !_busy;
            _btnRemove.Enabled = idle && e != null && e.Source == "Policy" &&
                !string.IsNullOrEmpty(e.PolicyHive) && !string.IsNullOrEmpty(e.PolicyValueName);
            _btnOpen.Enabled = idle && e != null &&
                ((!string.IsNullOrEmpty(e.Folder) && Directory.Exists(e.Folder)) ||
                 (!string.IsNullOrEmpty(e.ManifestPath) && File.Exists(e.ManifestPath)));
            _btnUndo.Enabled = idle && AuditIo.ReadLines(
                Path.Combine(AuditIo.DataDir, "browser-policy-undo.tsv")).Length > 0;
        }

        private void RemoveSelected()
        {
            BrowserExtension e = Selected();
            if (e == null || _busy) return;
            string msg = L.F("Delete the policy value {0} from {1}?", e.PolicyValueName, e.PolicyKey) +
                "\n\n" + L.T("Only this value is removed. A domain or MDM policy can apply it again at the next refresh.") +
                "\n\n" + L.T("A .reg backup and an exact undo record are created first.");
            if (!AeroDialog.Confirm(this, L.T("Remove extension policy"), msg, L.T("Remove policy"),
                L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _btnRemove.Enabled = false;
            _status.Text = L.T("Removing policy value…");
            Task.Run(delegate
            {
                string error, detail;
                bool ok = BrowserAudit.RemovePolicy(e, out error, out detail);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Remove failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Browser extension audit"), error, "warn");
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
                L.T("Restore the last deleted browser policy value?"),
                L.T("Undo"), L.T("Cancel"), "info", false)) return;
            _busy = true;
            _btnUndo.Enabled = false;
            Task.Run(delegate
            {
                string message;
                bool ok = BrowserAudit.UndoLast(out message);
                Safe(delegate
                {
                    _busy = false;
                    _status.Text = message;
                    _status.ForeColor = ok ? Theme.Text : Theme.Warn;
                    if (!ok) AeroDialog.Info(this, L.T("Browser extension audit"), message, "warn");
                    else LoadAudit();
                });
            });
        }

        private void OpenSelected()
        {
            BrowserExtension e = Selected();
            if (e == null) return;
            string target = e.Folder;
            if (string.IsNullOrEmpty(target) || !Directory.Exists(target))
                target = Path.GetDirectoryName(e.ManifestPath);
            if (string.IsNullOrEmpty(target) || !Directory.Exists(target)) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                    "\"" + target + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { AeroDialog.Info(this, L.T("Browser extension audit"), ex.Message, "warn"); }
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
