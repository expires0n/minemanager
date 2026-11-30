using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class DiskAnalyzeForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly AeroCard _folderCard, _fileCard;
        private readonly AeroGridView _folders, _files;
        private readonly Label _status;
        private readonly AeroButton _btnChoose, _btnAnalyze, _btnStop, _btnOpen;
        private string _root;
        private DiskReport _report;
        private CancellationTokenSource _cts;
        private bool _busy;
        private int _lastProgress;

        public DiskAnalyzeForm(string root)
        {
            _root = root;
            Text = L.T("Disk analysis");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(1000), Dpi.Scale(640));
            MinimumSize = new Size(Dpi.Scale(700), Dpi.Scale(440));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) Close();
            };
            FormClosing += delegate { if (_cts != null) _cts.Cancel(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Disk analysis"), _root);

            _btnOpen = Ui.Outline(L.T("Open location"), 110);
            _btnOpen.Enabled = false;
            _btnOpen.Click += delegate { OpenSelected(); };
            _bar.AddButton(_btnOpen);
            _btnStop = Ui.Outline(L.T("Stop"), 66);
            _btnStop.Enabled = false;
            _btnStop.Click += delegate { if (_cts != null) _cts.Cancel(); };
            _bar.AddButton(_btnStop);
            _btnAnalyze = Ui.Btn(L.T("Analyze"), 80);
            _btnAnalyze.Click += delegate { Analyze(); };
            _bar.AddButton(_btnAnalyze);
            _btnChoose = Ui.Outline(L.T("Choose folder…"), 116);
            _btnChoose.Click += delegate { ChooseFolder(); };
            _bar.AddButton(_btnChoose);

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

            Panel foot = new Panel();
            foot.Dock = DockStyle.Fill;
            foot.Margin = new Padding(0);
            foot.BackColor = Theme.Bg;

            _status = Ui.Lbl(L.T("Ready"), Aero.Small, Theme.Dim);
            _status.AutoSize = false;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            _status.Dock = DockStyle.Fill;
            foot.Controls.Add(_status);

            TableLayoutPanel split = new TableLayoutPanel();
            split.Dock = DockStyle.Fill;
            split.ColumnCount = 2;
            split.RowCount = 1;
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            split.BackColor = Theme.Bg;
            split.Margin = new Padding(0);
            body.Controls.Add(split, 0, 0);
            body.Controls.Add(foot, 0, 1);

            _folderCard = new AeroCard();
            _folderCard.Caption = L.T("Folders");
            _folderCard.CaptionHint = L.T("largest first");
            _folderCard.Dock = DockStyle.Fill;
            _folderCard.Margin = new Padding(0, 0, 6, 0);
            split.Controls.Add(_folderCard, 0, 0);

            _fileCard = new AeroCard();
            _fileCard.Caption = L.T("Largest files");
            _fileCard.CaptionHint = L.T("top 250");
            _fileCard.Dock = DockStyle.Fill;
            _fileCard.Margin = new Padding(6, 0, 0, 0);
            split.Controls.Add(_fileCard, 1, 0);

            _folders = NewGrid();
            _folders.Columns.Add(Col(L.T("Folder"), 180, DataGridViewAutoSizeColumnMode.Fill));
            _folders.Columns.Add(Col(L.T("Size"), 88, DataGridViewAutoSizeColumnMode.None));
            _folders.Columns.Add(Col(L.T("Share"), 62, DataGridViewAutoSizeColumnMode.None));
            _folders.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _folders.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _folders.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            { if (e.RowIndex >= 0) { _files.ClearSelection(); OpenSelected(); } };
            _folders.SelectionChanged += delegate { UpdateOpen(); };
            _folderCard.Controls.Add(_folders);

            _files = NewGrid();
            _files.Columns.Add(Col(L.T("File"), 180, DataGridViewAutoSizeColumnMode.None));
            _files.Columns.Add(Col(L.T("Size"), 82, DataGridViewAutoSizeColumnMode.None));
            _files.Columns.Add(Col(L.T("Folder"), 220, DataGridViewAutoSizeColumnMode.Fill));
            _files.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _files.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            { if (e.RowIndex >= 0) { _folders.ClearSelection(); OpenSelected(); } };
            _files.SelectionChanged += delegate { UpdateOpen(); };
            _fileCard.Controls.Add(_files);

            body.Resize += delegate { LayoutCards(); };
            LayoutCards();
            Shown += delegate { Analyze(); };
        }

        private static AeroGridView NewGrid()
        {
            AeroGridView g = new AeroGridView();
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.MultiSelect = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.RowHeadersVisible = false;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            g.EmptyText = L.T("No data yet.");
            g.EmptyHint = L.T("Choose a folder and run Analyze.");
            g.Dock = DockStyle.Fill;
            g.Margin = new Padding(10, 32, 10, 10);
            return g;
        }

        private static DataGridViewTextBoxColumn Col(string text, int width, DataGridViewAutoSizeColumnMode mode)
        {
            DataGridViewTextBoxColumn c = new DataGridViewTextBoxColumn();
            c.HeaderText = text;
            c.Width = width;
            c.MinimumWidth = 50;
            c.AutoSizeMode = mode;
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            return c;
        }

        private void LayoutCards()
        {
            if (_folderCard == null || _fileCard == null) return;
            _folderCard.Padding = new Padding(10, 26, 10, 10);
            _fileCard.Padding = new Padding(10, 26, 10, 10);
        }

        private void ChooseFolder()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = L.T("Choose the folder to analyze.");
                d.ShowNewFolderButton = false;
                d.SelectedPath = _root;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _root = d.SelectedPath;
                _bar.SetTitle(L.T("Disk analysis"), _root);
                Analyze();
            }
        }

        private void Analyze()
        {
            if (_busy || string.IsNullOrEmpty(_root)) return;
            _busy = true;
            _report = null;
            _folders.Rows.Clear();
            _files.Rows.Clear();
            _btnAnalyze.Enabled = false;
            _btnChoose.Enabled = false;
            _btnStop.Enabled = true;
            _btnOpen.Enabled = false;
            _status.Text = L.T("Scanning…");
            _status.ForeColor = Theme.Dim;
            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;
            _lastProgress = 0;

            Task.Run(delegate
            {
                DiskReport r = DiskAnalyzer.Analyze(_root, token, delegate(long bytes, long files, string dir)
                {
                    int now = Environment.TickCount;
                    if (now - _lastProgress < 120) return;
                    _lastProgress = now;
                    string text = L.F("{0} · {1} files — {2}", Fmt.Size(bytes), Fmt.Num(files), ShortPath(dir));
                    SafeStatus(text);
                });
                SafeFinish(r);
            });
        }

        private static string ShortPath(string path)
        {
            if (path == null) return "";
            return path.Length <= 64 ? path : "…" + path.Substring(path.Length - 62);
        }

        private void SafeStatus(string text)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate
                {
                    if (!IsDisposed) _status.Text = text;
                }));
            }
            catch { }
        }

        private void SafeFinish(DiskReport r)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(delegate { Finish(r); }));
            }
            catch { }
        }

        private void Finish(DiskReport r)
        {
            _busy = false;
            _btnAnalyze.Enabled = true;
            _btnChoose.Enabled = true;
            _btnStop.Enabled = false;
            if (_cts != null) { _cts.Dispose(); _cts = null; }
            _report = r;
            if (!string.IsNullOrEmpty(r.Error))
            {
                _status.Text = L.F("Analysis failed: {0}", r.Error);
                _status.ForeColor = Theme.Warn;
                return;
            }
            Populate(r);
            if (r.Cancelled)
            {
                _status.Text = L.F("Stopped · {0} · {1} files", Fmt.Size(r.Total), Fmt.Num(r.FileCount));
                _status.ForeColor = Theme.Warn;
            }
            else
            {
                _status.Text = L.F("{0} · {1} files · scanned", Fmt.Size(r.Total), Fmt.Num(r.FileCount));
                _status.ForeColor = Theme.Text;
            }
        }

        private void Populate(DiskReport r)
        {
            _folders.Rows.Clear();
            _files.Rows.Clear();
            for (int i = 0; i < r.Folders.Count; i++)
            {
                DiskFolderInfo f = r.Folders[i];
                int share = r.Total > 0 ? (int)Math.Round(100.0 * f.Size / r.Total) : 0;
                _folders.Rows.Add(f.Name, Fmt.Size(f.Size), L.Percent(share));
            }
            for (int i = 0; i < r.Files.Count; i++)
            {
                DiskFileInfo f = r.Files[i];
                string folder;
                try { folder = Path.GetDirectoryName(f.Path); }
                catch { folder = ""; }
                _files.Rows.Add(Path.GetFileName(f.Path), Fmt.Size(f.Size), folder);
            }
            _folderCard.CaptionHint = L.F("{0} folders", r.Folders.Count);
            _fileCard.CaptionHint = L.F("{0} files", r.Files.Count);
            UpdateOpen();
        }

        private void UpdateOpen()
        {
            _btnOpen.Enabled = !_busy && SelectedPath().Length > 0;
        }

        private string SelectedPath()
        {
            try
            {
                if (_files.SelectedRows.Count > 0 && _files.SelectedRows[0].Index >= 0 &&
                    _report != null && _files.SelectedRows[0].Index < _report.Files.Count)
                    return _report.Files[_files.SelectedRows[0].Index].Path;
                if (_folders.SelectedRows.Count > 0 && _folders.SelectedRows[0].Index >= 0 &&
                    _report != null && _folders.SelectedRows[0].Index < _report.Folders.Count)
                    return _report.Folders[_folders.SelectedRows[0].Index].Path;
            }
            catch { }
            return "";
        }

        private void OpenSelected()
        {
            string path = SelectedPath();
            if (path.Length == 0) return;
            try
            {
                string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                string args = File.Exists(path) ? "/select,\"" + path + "\"" : "\"" + path + "\"";
                ProcessStartInfo psi = new ProcessStartInfo(explorer, args);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                AeroDialog.Info(this, L.T("Disk analysis"), ex.Message, "warn");
            }
        }
    }
}
