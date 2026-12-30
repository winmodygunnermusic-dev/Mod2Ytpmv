using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

public class MainForm : Form {
    Song song;
    DataGridView grid = new DataGridView();
    TextBox[] paths = new TextBox[5];
    NumericUpDown[] tunes = new NumericUpDown[5];
    CheckBox module = new CheckBox(), voices = new CheckBox();
    Button open = new Button(), render = new Button(), folder = new Button(), visuals = new Button();
    ProgressBar bar = new ProgressBar();
    BackgroundWorker worker = new BackgroundWorker();

    public MainForm() {
        Text = "Mod2YTPMV"; ClientSize = new Size(720, 560); Font = new Font("Segoe UI", 9);
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        Place(open, "Open module...", 12, 12, 130);
        grid.SetBounds(12, 48, 696, 230);
        grid.AllowUserToAddRows = false; grid.RowHeadersVisible = false;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.EditMode = DataGridViewEditMode.EditOnEnter;
        grid.Columns.Add("ch", "Channel"); grid.Columns.Add("count", "Notes"); grid.Columns.Add("names", "Instruments");
        var role = new DataGridViewComboBoxColumn { HeaderText = "Plays", DataSource = Enum.GetValues(typeof(Role)), ValueType = typeof(Role) };
        grid.Columns.Add(role);
        for (int i = 0; i < 3; i++) grid.Columns[i].ReadOnly = true;
        Controls.Add(grid);
        Controls.Add(new Label { Text = "Source clips", Left = 12, Top = 290, Width = 100 });
        Place(folder, "Auto clips from folder...", 120, 284, 180);
        Place(visuals, "Auto visuals", 308, 284, 110);
        Controls.Add(new Label { Text = "Tune (semitones)", Left = 605, Top = 290, Width = 110 });
        for (int i = 0; i < 5; i++) {
            int y = 316 + i * 30;
            Controls.Add(new Label { Text = ((Role)i).ToString(), Left = 12, Top = y + 3, Width = 50 });
            var box = paths[i] = new TextBox { Left = 66, Top = y, Width = 440 };
            Controls.Add(box);
            var browse = new Button(); Place(browse, "Browse...", 514, y - 1, 80);
            browse.Click += (s, e) => {
                using (var d = new OpenFileDialog { Filter = "Video|*.mp4;*.avi;*.mkv;*.mov;*.wmv;*.webm|All files|*.*" })
                    if (d.ShowDialog() == DialogResult.OK) box.Text = d.FileName;
            };
            tunes[i] = new NumericUpDown { Left = 608, Top = y, Width = 100, Minimum = -36, Maximum = 36 };
            Controls.Add(tunes[i]);
        }
        module.Text = "Keep module audio"; module.Checked = true; module.SetBounds(12, 475, 160, 24);
        voices.Text = "Play clip sounds as instruments"; voices.Checked = true; voices.SetBounds(180, 475, 260, 24);
        Controls.Add(module); Controls.Add(voices);
        Place(render, "Render MP4...", 578, 474, 130); render.Enabled = false;
        bar.SetBounds(12, 515, 696, 24); Controls.Add(bar);

        folder.Click += (s, e) => {
            using (var d = new FolderBrowserDialog { Description = "Folder of source clips" })
                if (d.ShowDialog() == DialogResult.OK) Fill((p, t) => Auto.FromFolder(d.SelectedPath, p, t));
        };
        visuals.Click += (s, e) => Fill(Auto.Visuals);
        Shown += (s, e) => {
            foreach (var file in new[] { "ffmpeg.exe", "libopenmpt.dll" })
                if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file)))
                    MessageBox.Show(file + " is missing from the program folder. See TUTORIAL.md.");
        };

        open.Click += (s, e) => {
            using (var d = new OpenFileDialog { Filter = "Tracker modules|*.mod;*.xm;*.it;*.s3m;*.mptm|All files|*.*" }) {
                if (d.ShowDialog() != DialogResult.OK) return;
                try {
                    UseWaitCursor = true;
                    song = Song.Load(d.FileName);
                    grid.Rows.Clear();
                    for (int i = 0; i < song.Channels.Length; i++) {
                        var c = song.Channels[i];
                        grid.Rows.Add(i + 1, c.Count, c.Names, c.Role);
                    }
                    render.Enabled = true;
                } catch (Exception ex) { MessageBox.Show(ex.Message, "Could not open the module"); }
                finally { UseWaitCursor = false; }
            }
        };
        render.Click += (s, e) => {
            grid.EndEdit();
            for (int i = 0; i < song.Channels.Length; i++) song.Channels[i].Role = (Role)grid.Rows[i].Cells[3].Value;
            using (var d = new SaveFileDialog { Filter = "MP4 video|*.mp4" }) {
                if (d.ShowDialog() != DialogResult.OK) return;
                string output = d.FileName;
                string[] p = Array.ConvertAll(paths, x => x.Text.Trim());
                int[] t = Array.ConvertAll(tunes, x => (int)x.Value);
                bool m = module.Checked, v = voices.Checked;
                Busy(true);
                worker = new BackgroundWorker { WorkerReportsProgress = true };
                worker.DoWork += (a, b) => Render.Run(song, p, t, m, v, output, worker.ReportProgress);
                worker.ProgressChanged += (a, b) => bar.Value = b.ProgressPercentage;
                worker.RunWorkerCompleted += (a, b) => {
                    Busy(false); bar.Value = b.Error == null ? 100 : 0;
                    MessageBox.Show(b.Error == null ? "Rendered " + output : b.Error.Message);
                };
                worker.RunWorkerAsync();
            }
        };
        FormClosing += (s, e) => { if (worker.IsBusy) e.Cancel = true; };
    }
    void Fill(Action<string[], int[]> source) {
        var p = new string[5]; var t = new int[5];
        try {
            UseWaitCursor = true; Busy(true); Application.DoEvents();
            source(p, t);
            for (int i = 0; i < 5; i++) { paths[i].Text = p[i]; tunes[i].Value = t[i]; }
        } catch (Exception ex) { MessageBox.Show(ex.Message); }
        finally { UseWaitCursor = false; Busy(false); }
    }
    void Place(Button b, string text, int x, int y, int w) { b.Text = text; b.SetBounds(x, y, w, 27); Controls.Add(b); }
    void Busy(bool on) { open.Enabled = grid.Enabled = folder.Enabled = visuals.Enabled = !on; render.Enabled = !on && song != null; }

    [STAThread]
    static void Main() { Application.EnableVisualStyles(); Application.Run(new MainForm()); }
}
