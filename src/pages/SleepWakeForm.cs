using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MineManager
{
    internal class SleepWakeForm : Form
    {
        private readonly AeroCommandBar _bar;
        private readonly Label _status;
        private readonly AeroButton _btnRefresh, _btnArm, _btnIgnore, _btnUndo;
        private readonly AeroGridView _gridEvents, _gridBlockers, _gridDevices;
        private readonly AeroConsole _outTimers;
        private readonly AeroCard _eventsCard, _blockersCard, _devicesCard, _timersCard;
        private List<SleepEvent> _events = new List<SleepEvent>();
        private List<SleepBlocker> _blockers = new List<SleepBlocker>();
        private List<WakeDevice> _devices = new List<WakeDevice>();
        private bool _busy;

        public SleepWakeForm()
        {
            Text = L.T("Sleep & wake");
            Font = Aero.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(Dpi.Scale(1100), Dpi.Scale(760));
            MinimumSize = new Size(Dpi.Scale(760), Dpi.Scale(560));
            ShowIcon = false;
            ShowInTaskbar = false;
            KeyPreview = true;
            KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };

            _bar = new AeroCommandBar();
            _bar.Dock = DockStyle.Top;
            _bar.SetTitle(L.T("Sleep & wake"), L.T("wake history · blockers · armed devices"));

            _btnUndo = Ui.Outline(L.T("Undo last"), 132);
            _btnUndo.Enabled = false;
            _btnUndo.Click += delegate { UndoLast(); };
            _bar.AddButton(_btnUndo);
            _btnIgnore = Ui.Outline(L.T("Ignore requests"), 118);
            _btnIgnore.Enabled = false;
            _btnIgnore.Click += delegate { IgnoreSelected(); };
            _bar.AddButton(_btnIgnore);
            _btnArm = Ui.Outline(L.T("Disable wake"), 140);
            _btnArm.Enabled = false;
            _btnArm.Click += delegate { ToggleSelected(); };
            _bar.AddButton(_btnArm);
            _btnRefresh = Ui.Btn(L.T("Refresh"), 76);
            _btnRefresh.Click += delegate { LoadReport(); };
            _bar.AddButton(_btnRefresh);

            TableLayoutPanel body = new TableLayoutPanel();
            body.Dock = DockStyle.Fill;
            body.BackColor = Theme.Bg;
            body.Padding = new Padding(12, 10, 12, 4);
            body.ColumnCount = 1;
            body.RowCount = 5;
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 34));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 24));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 24));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 18));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute, Dpi.Scale(28)));
            Controls.Add(body);
            Controls.Add(_bar);

            _eventsCard = Card(L.T("Recent wake events"), L.T("Power-Troubleshooter · event 1"));
            _gridEvents = Grid(L.T("No wake events found."), L.T("Windows has not recorded a wake event yet."));
            _gridEvents.Columns.Add(Col(L.T("Time"), 150, DataGridViewAutoSizeColumnMode.None));
            _gridEvents.Columns.Add(Col(L.T("Source"), 170, DataGridViewAutoSizeColumnMode.None));
            _gridEvents.Columns.Add(Col(L.T("Detail"), 500, DataGridViewAutoSizeColumnMode.Fill));
            _eventsCard.Controls.Add(_gridEvents);
            body.Controls.Add(_eventsCard, 0, 0);

            _blockersCard = Card(L.T("What is keeping Windows awake?"), L.T("powercfg /requests"));
            _gridBlockers = Grid(L.T("No active sleep blocker."), L.T("A process, service or driver can hold a power request."));
            _gridBlockers.Columns.Add(Col(L.T("Type"), 110, DataGridViewAutoSizeColumnMode.None));
            _gridBlockers.Columns.Add(Col(L.T("Caller"), 560, DataGridViewAutoSizeColumnMode.Fill));
            _gridBlockers.SelectionChanged += delegate { UpdateButtons(); };
            _blockersCard.Controls.Add(_gridBlockers);
            body.Controls.Add(_blockersCard, 0, 1);

            _devicesCard = Card(L.T("Wake-capable devices"), L.T("armed · programmable"));
            _gridDevices = Grid(L.T("No wake-capable device found."), L.T("Some devices can wake the PC from sleep."));
            _gridDevices.Columns.Add(Col(L.T("Device"), 600, DataGridViewAutoSizeColumnMode.Fill));
            _gridDevices.Columns.Add(Col(L.T("State"), 130, DataGridViewAutoSizeColumnMode.None));
            _gridDevices.SelectionChanged += delegate { UpdateButtons(); };
            _gridDevices.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            { if (e.RowIndex >= 0) ToggleSelected(); };
            _devicesCard.Controls.Add(_gridDevices);
            body.Controls.Add(_devicesCard, 0, 2);

            _timersCard = Card(L.T("Wake timers"), L.T("powercfg /waketimers"));
            _outTimers = new AeroConsole();
            _outTimers.Dock = DockStyle.Fill;
            _outTimers.Margin = new Padding(10, 34, 10, 10);
            _timersCard.Controls.Add(_outTimers);
            body.Controls.Add(_timersCard, 0, 3);

            Panel foot = new Panel();
            foot.Dock = DockStyle.Fill;
            foot.Margin = new Padding(0);
            foot.BackColor = Theme.Bg;
            body.Controls.Add(foot, 0, 4);
            _status = Ui.Lbl(L.T("Ready"), Aero.Small, Theme.Dim);
            _status.AutoSize = false;
            _status.Dock = DockStyle.Fill;
            _status.TextAlign = ContentAlignment.MiddleLeft;
            foot.Controls.Add(_status);

            Shown += delegate { LoadReport(); };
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

        private AeroCard Card(string caption, string hint)
        {
            AeroCard card = new AeroCard();
            card.Caption = caption;
            card.CaptionHint = hint;
            card.Dock = DockStyle.Fill;
            card.Margin = new Padding(0, 0, 0, 8);
            card.Padding = new Padding(10, 34, 10, 10);
            return card;
        }

        private AeroGridView Grid(string empty, string hint)
        {
            AeroGridView g = new AeroGridView();
            g.ReadOnly = true;
            g.AllowUserToAddRows = false;
            g.AllowUserToDeleteRows = false;
            g.MultiSelect = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            g.RowHeadersVisible = false;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            g.EmptyText = empty;
            g.EmptyHint = hint;
            g.Dock = DockStyle.Fill;
            g.Margin = new Padding(0);
            return g;
        }

        private void LoadReport()
        {
            if (_busy) return;
            _busy = true;
            _btnRefresh.Enabled = false;
            _btnArm.Enabled = false;
            _btnIgnore.Enabled = false;
            _btnUndo.Enabled = false;
            _status.Text = L.T("Reading sleep and wake information…");
            _status.ForeColor = Theme.Dim;
            Task.Run(delegate
            {
                SleepReport report = null;
                string error = "";
                try { report = SleepWake.Read(); }
                catch (Exception ex) { error = ex.Message; }
                Safe(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    if (report == null)
                    {
                        _status.Text = L.F("Could not read sleep information: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        UpdateButtons();
                        return;
                    }
                    _events = report.Events;
                    _blockers = report.Blockers;
                    _devices = report.Devices;
                    _lastTimers = report.Timers;
                    Populate();
                    if (report.Note.Length > 0)
                    {
                        _status.Text = report.Note;
                        _status.ForeColor = Theme.Warn;
                    }
                    else
                    {
                        _status.Text = L.F("{0} wake events · {1} blockers · {2} devices",
                            _events.Count, _blockers.Count, _devices.Count);
                        _status.ForeColor = Theme.Text;
                    }
                    UpdateButtons();
                });
            });
        }

        private void Populate()
        {
            _gridEvents.Rows.Clear();
            for (int i = 0; i < _events.Count; i++)
            {
                SleepEvent e = _events[i];
                _gridEvents.Rows.Add(e.TimeText, e.Source, e.Detail);
            }
            _eventsCard.CaptionHint = L.F("{0} events", _events.Count);

            _gridBlockers.Rows.Clear();
            for (int i = 0; i < _blockers.Count; i++)
            {
                SleepBlocker b = _blockers[i];
                _gridBlockers.Rows.Add(b.Type, b.Caller);
            }
            _blockersCard.CaptionHint = L.F("{0} requests", _blockers.Count);

            _gridDevices.Rows.Clear();
            for (int i = 0; i < _devices.Count; i++)
            {
                WakeDevice d = _devices[i];
                _gridDevices.Rows.Add(d.Name, d.Armed ? L.T("Armed") : L.T("Programmable"));
            }
            _devicesCard.CaptionHint = L.F("{0} devices", _devices.Count);

            _outTimers.Clear();
            if (string.IsNullOrEmpty(_lastTimers)) _outTimers.Append(L.T("No wake timer is armed."));
            else _outTimers.Append(_lastTimers);
        }

        private string _lastTimers = "";

        private SleepBlocker SelectedBlocker()
        {
            try
            {
                if (_gridBlockers.CurrentRow == null) return null;
                int i = _gridBlockers.CurrentRow.Index;
                return i >= 0 && i < _blockers.Count ? _blockers[i] : null;
            }
            catch { return null; }
        }

        private WakeDevice SelectedDevice()
        {
            try
            {
                if (_gridDevices.CurrentRow == null) return null;
                int i = _gridDevices.CurrentRow.Index;
                return i >= 0 && i < _devices.Count ? _devices[i] : null;
            }
            catch { return null; }
        }

        private void UpdateButtons()
        {
            bool idle = !_busy;
            WakeDevice d = SelectedDevice();
            SleepBlocker b = SelectedBlocker();
            _btnArm.Enabled = idle && d != null;
            _btnArm.Text = d != null && d.Armed ? L.T("Disable wake") : L.T("Enable wake");
            _btnIgnore.Enabled = idle && b != null;
            _btnUndo.Enabled = idle && AuditIo.ReadLines(
                System.IO.Path.Combine(AuditIo.DataDir, "sleep-undo.tsv")).Length > 0;
        }

        private void ToggleSelected()
        {
            WakeDevice d = SelectedDevice();
            if (d == null || _busy) return;
            bool arm = !d.Armed;
            string action = arm ? L.T("Enable wake") : L.T("Disable wake");
            string msg = arm
                ? L.F("Allow {0} to wake this PC from sleep?", d.Name)
                : L.F("Stop {0} from waking this PC?", d.Name);
            if (!arm) msg += "\n\n" + L.T("If this is a network adapter, Wake-on-LAN will stop working.");
            if (!AeroDialog.Confirm(this, action, msg, action, L.T("Cancel"), "warn", !arm)) return;
            _busy = true;
            _btnArm.Enabled = false;
            _btnIgnore.Enabled = false;
            _status.Text = L.F("{0}…", action);
            Task.Run(delegate
            {
                string error;
                bool ok = SleepWake.SetArmed(d, arm, out error);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Change failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Sleep & wake"), error, "warn");
                        UpdateButtons();
                    }
                    else
                    {
                        LoadReport();
                    }
                });
            });
        }

        private void IgnoreSelected()
        {
            SleepBlocker b = SelectedBlocker();
            if (b == null || _busy) return;
            string msg = L.F("Ignore SYSTEM power requests from {0}?\n\nThis does not stop the process; it only stops it from keeping Windows awake. The previous override is recorded for Undo.", b.Caller);
            if (!AeroDialog.Confirm(this, L.T("Ignore sleep request"), msg, L.T("Ignore"), L.T("Cancel"), "warn", true)) return;
            _busy = true;
            _btnArm.Enabled = false;
            _btnIgnore.Enabled = false;
            _status.Text = L.T("Updating power request override…");
            Task.Run(delegate
            {
                string error, detail;
                bool ok = SleepWake.IgnoreSleepRequests(b, out error, out detail);
                Safe(delegate
                {
                    _busy = false;
                    if (!ok)
                    {
                        _status.Text = L.F("Override failed: {0}", error);
                        _status.ForeColor = Theme.Warn;
                        AeroDialog.Info(this, L.T("Sleep & wake"), error, "warn");
                        UpdateButtons();
                    }
                    else
                    {
                        _status.Text = detail;
                        _status.ForeColor = Theme.Text;
                        LoadReport();
                    }
                });
            });
        }

        private void UndoLast()
        {
            if (_busy) return;
            if (!AeroDialog.Confirm(this, L.T("Undo last change"),
                L.T("Restore the previous wake arming or power request override?"),
                L.T("Undo"), L.T("Cancel"), "info", false)) return;
            _busy = true;
            _btnArm.Enabled = false;
            _btnIgnore.Enabled = false;
            _btnUndo.Enabled = false;
            Task.Run(delegate
            {
                string message;
                bool ok = SleepWake.UndoLast(out message);
                Safe(delegate
                {
                    _busy = false;
                    _status.Text = message;
                    _status.ForeColor = ok ? Theme.Text : Theme.Warn;
                    if (!ok) AeroDialog.Info(this, L.T("Sleep & wake"), message, "warn");
                    else LoadReport();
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
