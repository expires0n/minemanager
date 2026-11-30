using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class TrustAuditForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly AeroCard _card;
        private readonly AeroSearchBox _search;
        private readonly AeroGridView _grid;
        private readonly Label _status;
        private readonly AeroButton _btnRefresh, _btnRemove, _btnUndo;
        private List<TrustItem> _all = new List<TrustItem>();
        private List<TrustItem> _view = new List<TrustItem>();
        private bool _busy;

        public TrustAuditForm()
        {
            Text = L.T("Trust exceptions audit");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(1120), Dpi.Scale(660));
            MinimumSize = new Size(Dpi.Scale(780), Dpi.Scale(460));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Trust exceptions audit"),
                L.T("Defender exclusions · certificate stores"));

            _btnUndo = Ui.Outline(L.T("Undo last"), 132);
            _btnUndo.Click += delegate { UndoLast(); };
            _bar.AddButton(_btnUndo);
            _btnRemove = Ui.Outline(L.T("Remove exception"), 132);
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
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.Scale(30)));
            Controls.Add(body);
            Controls.Add(_bar);

            _card = new AeroCard();
            _card.Caption = L.T("Trust exceptions");
            _card.CaptionHint = L.T("loading…");
            _card.Dock = DockStyle.Fill;
            _card.Margin = new Padding(0);
            _card.Padding = new Padding(10, Dpi.Scale(68), 10, 10);
            body.Controls.Add(_card, 0, 0);

            _search = new AeroSearchBox(L.T("Search path, process, certificate..."));
            _search.AccessibleName = L.T("Search path, process, certificate...");
            _search.SetBounds(Dpi.Scale(12), Dpi.Scale(34), Dpi.Scale(350), Aero.FieldH);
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
            _grid.EmptyText = L.T("No trust exceptions found.");
            _grid.EmptyHint = L.T("Defender exclusions and user certificate stores are checked.");
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0);
            _grid.Columns.Add(Col(L.T("Category"), 90, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Scope"), 100, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Name"), 260, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Detail"), 420, DataGridViewAutoSizeColumnMode.Fill));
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
            _status.Text = L.T("Reading Defender exclusions and certificate stores…");
            _status.ForeColor = Theme.Dim;
            Task.Run(delegate
            {
                TrustReport report = null;
                try { report = TrustAudit.Scan(); }
                catch (Exception ex)
                {
                    report = new TrustReport();
                    report.Note = ex.Message;
                }
                Safe(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    _all = report.Items;
                    Filter();
                    string message = L.F("{0} trust entries", _all.Count);
                    if (!report.DefenderAvailable) message += " · " + L.T("Defender preferences unavailable");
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
            _view = new List<TrustItem>();
            for (int i = 0; i < _all.Count; i++)
            {
                TrustItem t = _all[i];
                if (q.Length > 0 &&
                    t.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    t.Detail.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    t.Category.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    t.Scope.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _view.Add(t);
            }
            _grid.Rows.Clear();
            for (int i = 0; i < _view.Count; i++)
            {
                TrustItem t = _view[i];
                _grid.Rows.Add(t.Category, t.Scope, t.Name, t.Detail, AuditIo.RiskText(t.Risk));
            }
            _card.CaptionHint = L.F("{0} rows", _view.Count);
            UpdateButtons();
        }

        private TrustItem Selected()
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
            TrustItem t = Selected();
            bool idle = !_busy;
            _btnRemove.Enabled = idle && t != null && t.Fixable;
            _btnUndo.Enabled = idle && AuditIo.ReadLines(
                Path.Combine(AuditIo.DataDir, "trust-undo.tsv")).Length > 0;
        }

        private void RemoveSelected()
        {
            TrustItem t = Selected();
            if (t == null || _busy) return;
            string msg = L.F("{0}\n\n{1}\n\n{2}", t.Name, t.Detail,
                L.T("This removes one trust exception. A backup and an exact undo record are created first."));
            if (t.Managed) msg += "\n\n" + L.T("This entry is policy-managed and may return.");
            if (!AeroDialog.Confirm(this, L.T("Remove trust exception"), msg, L.T("Remove"),
                L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _btnRemove.Enabled = false;
            _status.Text = L.T("Removing trust exception…");
            Task.Run(delegate
            {
                string error, detail;
                bool ok = TrustAudit.Reset(t, out error, out detail);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Remove failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Trust exceptions audit"), error, "warn");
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
                L.T("Restore the last removed trust exception?"),
                L.T("Undo"), L.T("Cancel"), "info", false)) return;
            _busy = true;
            _btnUndo.Enabled = false;
            Task.Run(delegate
            {
                string message;
                bool ok = TrustAudit.UndoLast(out message);
                Safe(delegate
                {
                    _busy = false;
                    _status.Text = message;
                    _status.ForeColor = ok ? Theme.Text : Theme.Warn;
                    if (!ok) AeroDialog.Info(this, L.T("Trust exceptions audit"), message, "warn");
                    else LoadAudit();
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
    }
}
