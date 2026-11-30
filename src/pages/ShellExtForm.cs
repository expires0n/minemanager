using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class ShellExtForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly AeroCard _card;
        private readonly AeroSearchBox _search;
        private readonly AeroToggle _showMicrosoft;
        private readonly AeroGridView _grid;
        private readonly Label _status;
        private readonly AeroButton _btnRefresh, _btnBlock, _btnUndo, _btnRestart, _btnPackaged;
        private List<ShellExtension> _all = new List<ShellExtension>();
        private List<ShellExtension> _view = new List<ShellExtension>();
        private bool _busy;

        public ShellExtForm()
        {
            Text = L.T("Shell extensions");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(1080), Dpi.Scale(650));
            MinimumSize = new Size(Dpi.Scale(760), Dpi.Scale(460));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Shell extensions"), L.T("Explorer context menus · classic and packaged"));

            _btnRestart = Ui.Outline(L.T("Restart Explorer"), 148);
            _btnRestart.Click += delegate { RestartExplorer(); };
            _bar.AddButton(_btnRestart);
            _btnUndo = Ui.Outline(L.T("Undo last"), 132);
            _btnUndo.Click += delegate { UndoLast(); };
            _bar.AddButton(_btnUndo);
            _btnBlock = Ui.Outline(L.T("Block"), 88);
            _btnBlock.Enabled = false;
            _btnBlock.Click += delegate { ToggleSelected(); };
            _bar.AddButton(_btnBlock);
            _btnPackaged = Ui.Outline(L.T("Scan packaged"), 112);
            _btnPackaged.Click += delegate { LoadPackaged(); };
            _bar.AddButton(_btnPackaged);
            _btnRefresh = Ui.Btn(L.T("Refresh"), 76);
            _btnRefresh.Click += delegate { LoadExtensions(); };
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
            _card.Caption = L.T("Context-menu handlers");
            _card.CaptionHint = L.T("loading…");
            _card.Dock = DockStyle.Fill;
            _card.Margin = new Padding(0);
            _card.Padding = new Padding(10, Dpi.Scale(68), 10, 10);
            body.Controls.Add(_card, 0, 0);

            _search = new AeroSearchBox(L.T("Search extensions..."));
            _search.AccessibleName = L.T("Search extensions...");
            _search.SetBounds(Dpi.Scale(12), Dpi.Scale(34), Dpi.Scale(280), Aero.FieldH);
            _search.Box.TextChanged += delegate { Filter(); };
            _card.Controls.Add(_search);
            _search.BringToFront();

            _showMicrosoft = new AeroToggle(L.T("Show Microsoft handlers"));
            _showMicrosoft.SetBounds(Dpi.Scale(304), Dpi.Scale(31), Dpi.Scale(200), Dpi.Scale(26));
            _showMicrosoft.BackColor = Theme.Surface;
            _showMicrosoft.CheckedChanged += delegate { LoadExtensions(); };
            _card.Controls.Add(_showMicrosoft);
            _showMicrosoft.BringToFront();

            _grid = new AeroGridView();
            _grid.ReadOnly = true;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.MultiSelect = false;
            _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            _grid.RowHeadersVisible = false;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            _grid.EmptyText = L.T("No shell extensions found.");
            _grid.EmptyHint = L.T("Turn on Microsoft handlers to include the built-in entries.");
            _grid.Dock = DockStyle.Fill;
            _grid.Margin = new Padding(0);
            _grid.Columns.Add(Col(L.T("Name"), 260, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Publisher"), 180, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("Scope"), 100, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("State"), 100, DataGridViewAutoSizeColumnMode.None));
            _grid.Columns.Add(Col(L.T("File"), 380, DataGridViewAutoSizeColumnMode.Fill));
            _grid.SelectionChanged += delegate { UpdateButtons(); };
            _grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            { if (e.RowIndex >= 0) ToggleSelected(); };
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

            Shown += delegate { LoadExtensions(); };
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

        private void LoadExtensions()
        {
            if (_busy) return;
            _busy = true;
            _btnRefresh.Enabled = false;
            _status.Text = L.T("Reading shell extensions…");
            _status.ForeColor = Theme.Dim;
            bool showMs = _showMicrosoft.Checked;
            Task.Run(delegate
            {
                List<ShellExtension> list = null;
                string error = "";
                try { list = ShellExt.Scan(showMs); }
                catch (Exception ex) { error = ex.Message; }
                Safe(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    if (list == null)
                    {
                        _status.Text = L.F("Could not read shell extensions: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        UpdateButtons();
                        return;
                    }
                    _all = list;
                    Filter();
                    _status.Text = L.F("{0} shell extensions", _all.Count);
                    _status.ForeColor = Theme.Text;
                    UpdateButtons();
                });
            });
        }

        private void LoadPackaged()
        {
            if (_busy) return;
            _busy = true;
            _btnPackaged.Enabled = false;
            _status.Text = L.T("Reading packaged verbs…");
            Task.Run(delegate
            {
                string note;
                List<ShellExtension> list = null;
                string error = "";
                try { list = ShellExt.ScanPackaged(out note); }
                catch (Exception ex) { error = ex.Message; note = error; }
                Safe(delegate
                {
                    _busy = false;
                    _btnPackaged.Enabled = true;
                    if (list == null)
                    {
                        _status.Text = L.F("Could not read packaged verbs: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        UpdateButtons();
                        return;
                    }
                    for (int i = 0; i < list.Count; i++) _all.Add(list[i]);
                    Filter();
                    _status.Text = note.Length > 0 ? note : L.F("{0} packaged verbs", list.Count);
                    _status.ForeColor = note.Length > 0 ? Theme.Warn : Theme.Text;
                    UpdateButtons();
                });
            });
        }

        private void Filter()
        {
            string q = (_search.Box.Text ?? "").Trim();
            _view = new List<ShellExtension>();
            for (int i = 0; i < _all.Count; i++)
            {
                ShellExtension e = _all[i];
                if (q.Length > 0 &&
                    e.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Company.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Dll.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    e.Scope.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                _view.Add(e);
            }
            _grid.Rows.Clear();
            for (int i = 0; i < _view.Count; i++)
            {
                ShellExtension e = _view[i];
                _grid.Rows.Add(e.Name, string.IsNullOrEmpty(e.Company) ? L.T("Unknown") : e.Company,
                    e.Packaged ? L.T("Packaged") : (e.Scope + " · " + e.View),
                    e.Blocked ? L.T("Blocked") : (e.Missing ? L.T("Missing file") : L.T("Active")),
                    e.Packaged ? e.Package : e.Dll);
            }
            _card.CaptionHint = L.F("{0} handlers", _view.Count);
            UpdateButtons();
        }

        private ShellExtension Selected()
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
            ShellExtension e = Selected();
            bool idle = !_busy;
            _btnBlock.Enabled = idle && e != null;
            _btnBlock.Text = e != null && e.Blocked ? L.T("Unblock") : L.T("Block");
            _btnUndo.Enabled = idle && AuditIo.ReadLines(
                System.IO.Path.Combine(AuditIo.DataDir, "shell-ext-undo.tsv")).Length > 0;
        }

        private void ToggleSelected()
        {
            ShellExtension e = Selected();
            if (e == null || _busy) return;
            bool block = !e.Blocked;
            string action = block ? L.T("Block shell extension") : L.T("Unblock shell extension");
            string msg = block
                ? L.F("Hide {0} from Explorer context menus?\n\nThis writes the standard block list. Restart Explorer to apply it. Undo restores the previous value.", e.Name)
                : L.F("Show {0} in Explorer context menus again?", e.Name);
            if (e.Packaged && block)
                msg += "\n\n" + L.T("This is a packaged verb. Blocking is best-effort; the package may ignore the block list.");
            if (!AeroDialog.Confirm(this, action, msg, block ? L.T("Block") : L.T("Unblock"),
                L.T("Cancel"), "warn", block)) return;
            _busy = true;
            _btnBlock.Enabled = false;
            _status.Text = L.F("{0}…", action);
            Task.Run(delegate
            {
                string error, detail;
                bool ok = ShellExt.SetBlocked(e, block, out error, out detail);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Change failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Shell extensions"), error, "warn");
                        UpdateButtons();
                    }
                    else
                    {
                        _status.Text = detail;
                        _status.ForeColor = Theme.Text;
                        LoadExtensions();
                    }
                });
            });
        }

        private void UndoLast()
        {
            if (_busy) return;
            if (!AeroDialog.Confirm(this, L.T("Undo last change"),
                L.T("Restore the previous block-list value for the last changed handler?"),
                L.T("Undo"), L.T("Cancel"), "info", false)) return;
            _busy = true;
            _btnUndo.Enabled = false;
            Task.Run(delegate
            {
                string message;
                bool ok = ShellExt.UndoLast(out message);
                Safe(delegate
                {
                    _busy = false;
                    _status.Text = message;
                    _status.ForeColor = ok ? Theme.Text : Theme.Warn;
                    if (!ok) AeroDialog.Info(this, L.T("Shell extensions"), message, "warn");
                    else LoadExtensions();
                });
            });
        }

        private void RestartExplorer()
        {
            if (_busy) return;
            if (!AeroDialog.Confirm(this, L.T("Restart Explorer"),
                L.T("Explorer will close and reopen. Open File Explorer windows will be closed. Continue?"),
                L.T("Restart"), L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _btnRestart.Enabled = false;
            _status.Text = L.T("Restarting Explorer…");
            Task.Run(delegate
            {
                string error;
                bool ok = ShellExt.RestartExplorer(out error);
                Safe(delegate
                {
                    _busy = false;
                    _btnRestart.Enabled = true;
                    if (!ok)
                    {
                        _status.Text = L.F("Explorer restart failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Shell extensions"), error, "warn");
                    }
                    else
                    {
                        _status.Text = L.T("Explorer restarted.");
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
    }
}
