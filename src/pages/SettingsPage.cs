using System;
using System.Drawing;
using System.Windows.Forms;

namespace MineManager
{
    internal class SettingsPage : UserControl
    {
        private AeroCommandBar _cmd;
        private Panel _body;
        private AeroCard _langCard, _themeCard, _behaviorCard, _dataCard;
        private AeroButton _btnEn, _btnTr, _btnLight, _btnDark, _btnLog, _btnExport, _btnImport;
        private AeroCheck _chkRestore;
        private Label _note;

        public SettingsPage()
        {
            BackColor = Theme.Bg;
            Padding = new Padding(0);
            DoubleBuffered = true;

            _cmd = new AeroCommandBar();
            _cmd.Dock = DockStyle.Top;
            _cmd.SetTitle(L.T("Settings"), L.T("Language · appearance · data"));
            Controls.Add(_cmd);

            _body = new Panel();
            _body.Dock = DockStyle.Fill;
            _body.BackColor = Theme.Bg;
            _body.Padding = new Padding(12, 10, 12, 10);
            Controls.Add(_body);
            _body.BringToFront();

            // ------------------------------------------------------- language
            _langCard = new AeroCard();
            _langCard.Caption = L.T("Language");
            _langCard.CaptionHint = L.T("Interface language");
            _body.Controls.Add(_langCard);

            _btnEn = new AeroButton("English");
            _btnEn.Size = new Size(88, Aero.ButtonH);
            _btnEn.Selected = !L.IsTr;
            _btnEn.SurroundColor = Theme.Surface;
            _btnEn.Click += delegate { ChooseLanguage("en"); };
            _langCard.Controls.Add(_btnEn);

            _btnTr = new AeroButton("Türkçe");
            _btnTr.Size = new Size(88, Aero.ButtonH);
            _btnTr.Selected = L.IsTr;
            _btnTr.SurroundColor = Theme.Surface;
            _btnTr.Click += delegate { ChooseLanguage("tr"); };
            _langCard.Controls.Add(_btnTr);

            // ------------------------------------------------------ appearance
            _themeCard = new AeroCard();
            _themeCard.Caption = L.T("Appearance");
            _themeCard.CaptionHint = L.T("Window and control colors");
            _body.Controls.Add(_themeCard);

            _btnLight = new AeroButton(L.T("Light"));
            _btnLight.Size = new Size(88, Aero.ButtonH);
            _btnLight.Selected = !AppSettings.Dark;
            _btnLight.SurroundColor = Theme.Surface;
            _btnLight.Click += delegate { ChooseTheme(false); };
            _themeCard.Controls.Add(_btnLight);

            _btnDark = new AeroButton(L.T("Dark"));
            _btnDark.Size = new Size(88, Aero.ButtonH);
            _btnDark.Selected = AppSettings.Dark;
            _btnDark.SurroundColor = Theme.Surface;
            _btnDark.Click += delegate { ChooseTheme(true); };
            _themeCard.Controls.Add(_btnDark);

            // ------------------------------------------------------- behavior
            _behaviorCard = new AeroCard();
            _behaviorCard.Caption = L.T("Safety");
            _behaviorCard.CaptionHint = L.T("Before dangerous changes");
            _body.Controls.Add(_behaviorCard);

            _chkRestore = new AeroCheck(L.T("Create a System Restore point before a dangerous batch"));
            _chkRestore.Checked = AppSettings.RestorePointBeforeDanger;
            _chkRestore.CheckStateChanged += delegate
            {
                AppSettings.SetRestorePointBeforeDanger(_chkRestore.Checked);
                Shell.Toast(L.T("Saved."), Aero.Success);
            };
            _behaviorCard.Controls.Add(_chkRestore);

            _btnLog = Ui.Outline(L.T("Open log folder"), 128);
            _btnLog.Click += delegate { AppLog.OpenFolder(); };
            _behaviorCard.Controls.Add(_btnLog);

            // ----------------------------------------------------------- data
            _dataCard = new AeroCard();
            _dataCard.Caption = L.T("Settings file");
            _dataCard.CaptionHint = L.T("Export or import");
            _body.Controls.Add(_dataCard);

            _btnExport = Ui.Outline(L.T("Export..."), 92);
            _btnExport.Click += delegate { ExportSettings(); };
            _dataCard.Controls.Add(_btnExport);

            _btnImport = Ui.Outline(L.T("Import..."), 92);
            _btnImport.Click += delegate { ImportSettings(); };
            _dataCard.Controls.Add(_btnImport);

            _note = Ui.Lbl(L.T("Changes apply immediately.") + " " +
                L.T("Settings are stored in MineManager.ini next to the application (fallback: %APPDATA%\\MineManager\\settings.ini).") + " " +
                L.T("The log rotates at 4 MB; the previous file is kept as MineManager.log.1."),
                Aero.Small, Theme.Dim);
            _note.AutoSize = false;
            _note.AutoEllipsis = true;
            _note.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _body.Controls.Add(_note);

            Resize += delegate { LayoutCards(); };
            LayoutCards();
        }

        private void LayoutCards()
        {
            int w = Math.Max(200, _body.ClientSize.Width - 24);
            _langCard.SetBounds(12, 10, w, 92);
            _themeCard.SetBounds(12, 112, w, 92);
            _behaviorCard.SetBounds(12, 214, w, 92);
            _dataCard.SetBounds(12, 316, w, 92);
            _note.SetBounds(14, 418, Math.Max(100, w - 4), 54);
            _btnEn.Location = new Point(14, 44);
            _btnTr.Location = new Point(108, 44);
            _btnLight.Location = new Point(14, 44);
            _btnDark.Location = new Point(108, 44);
            _chkRestore.SetBounds(14, 42, Math.Max(160, w - Dpi.Scale(160)), Dpi.Scale(24));
            _btnLog.Location = new Point(Math.Max(14, w - Dpi.Scale(142)), 42);
            _btnExport.Location = new Point(14, 44);
            _btnImport.Location = new Point(114, 44);
        }

        private void ChooseLanguage(string code)
        {
            if (L.Lang == code) return;
            AppSettings.SetLanguage(code);
            Reload();
        }

        private void ChooseTheme(bool dark)
        {
            if (AppSettings.Dark == dark) return;
            AppSettings.SetTheme(dark);
            Reload();
        }

        private void ExportSettings()
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = L.T("Export settings");
                d.FileName = "MineManager-settings.ini";
                d.Filter = "INI (*.ini)|*.ini|All files (*.*)|*.*";
                d.OverwritePrompt = true;
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                string error;
                if (AppSettings.ExportFile(d.FileName, out error))
                    Shell.Toast(L.T("Settings exported."), Aero.Success);
                else
                    AeroDialog.Info(FindForm(), L.T("Export failed"), error, "warn");
            }
        }

        private void ImportSettings()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = L.T("Import settings");
                d.Filter = "INI (*.ini)|*.ini|All files (*.*)|*.*";
                d.CheckFileExists = true;
                if (d.ShowDialog(FindForm()) != DialogResult.OK) return;
                if (!AeroDialog.Confirm(FindForm(), L.T("Import settings?"),
                    L.T("Language, theme and the restore-point preference are replaced by the values in this file. Other settings are ignored."),
                    L.T("Import"), L.T("Cancel"), "info", false)) return;
                string error;
                if (AppSettings.ImportFile(d.FileName, out error))
                {
                    Shell.Toast(L.T("Settings imported."), Aero.Success);
                    Reload();
                }
                else AeroDialog.Info(FindForm(), L.T("Import failed"), error, "warn");
            }
        }

        private void Reload()
        {
            MainForm m = Shell.MainForm as MainForm;
            if (m == null) return;
            try
            {
                m.BeginInvoke(new Action(delegate { m.ApplyPreferences(9); }));
            }
            catch { }
        }
    }
}
