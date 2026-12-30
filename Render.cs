using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

public class Clip {
    public List<Bitmap> Frames = new List<Bitmap>();
    public short[] Sound = new short[0];
}

public static class Render {
    const int W = 1280, H = 720, Fps = 30, CW = 640, CH = 360;

    static Process Ffmpeg(string args, bool input) {
        var p = new Process();
        p.StartInfo = new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe"), "-v error " + args) {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = input, RedirectStandardOutput = !input, RedirectStandardError = true };
        return p;
    }

    static byte[] Capture(string args) {
        using (var p = Ffmpeg(args, false)) {
            p.Start(); p.BeginErrorReadLine();
            var ms = new MemoryStream(); p.StandardOutput.BaseStream.CopyTo(ms);
            p.WaitForExit(); return ms.ToArray();
        }
    }

    // Uses the first 2 seconds of each source.
    static Clip LoadClip(string path) {
        var clip = new Clip();
        byte[] v = Capture(string.Format("-i \"{0}\" -t 2 -an -vf \"scale={1}:{2}:force_original_aspect_ratio=increase,crop={1}:{2},fps={3}\" -f rawvideo -pix_fmt bgra -", path, CW, CH, Fps));
        for (int off = 0; off + CW * CH * 4 <= v.Length; off += CW * CH * 4) {
            var b = new Bitmap(CW, CH, PixelFormat.Format32bppRgb);
            var d = b.LockBits(new Rectangle(0, 0, CW, CH), ImageLockMode.WriteOnly, b.PixelFormat);
            Marshal.Copy(v, off, d.Scan0, CW * CH * 4); b.UnlockBits(d);
            clip.Frames.Add(b);
        }
        if (clip.Frames.Count == 0) throw new Exception("No video frames in " + path);
        byte[] a = Capture(string.Format("-i \"{0}\" -t 2 -vn -ac 1 -ar {1} -f s16le -", path, Song.Rate));
        clip.Sound = new short[a.Length / 2];
        Buffer.BlockCopy(a, 0, clip.Sound, 0, clip.Sound.Length * 2);
        return clip;
    }

    static void WriteWav(string path, Song song, Dictionary<Role, Clip> clips, int[] tune, bool module, bool voices) {
        var mix = new float[song.Audio.Length];
        if (module) for (int i = 0; i < mix.Length; i++) mix[i] = song.Audio[i] * (voices ? 0.6f : 1f);
        if (voices) foreach (var n in song.Notes) {
            Role role = song.Channels[n.Channel].Role; Clip c;
            if (role == Role.Off || !clips.TryGetValue(role, out c) || c.Sound.Length < 2) continue;
            var step = new double[3];
            int[] arp = { 0, n.ArpX, n.ArpY };
            for (int k = 0; k < 3; k++)   // drums keep their original pitch
                step[k] = role == Role.Drum ? 1 : Math.Pow(2, (n.Pitch - 61 + tune[(int)role] + arp[k]) / 12.0);
            int from = (int)(n.Start * Song.Rate), to = Math.Min((int)(n.End * Song.Rate), mix.Length / 2);
            if (role == Role.Drum) to = Math.Min(from + c.Sound.Length, mix.Length / 2);
            double pos = 0;
            for (int i = from; i < to && pos < c.Sound.Length - 1; i++) {
                int j = (int)pos; double f = pos - j;
                float s = (float)(c.Sound[j] * (1 - f) + c.Sound[j + 1] * f) * 0.35f * Math.Min(1f, (to - i) / 220f);
                mix[i * 2] += s; mix[i * 2 + 1] += s;
                pos += step[(i - from) / (Song.Rate / 50) % 3];
            }
        }
        using (var w = new BinaryWriter(File.Create(path))) {
            int len = mix.Length * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + len);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)2);
            w.Write(Song.Rate); w.Write(Song.Rate * 4); w.Write((short)4); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(len);
            foreach (float s in mix) w.Write((short)Math.Max(-32768f, Math.Min(32767f, s)));
        }
    }

    public static void Run(Song song, string[] paths, int[] tune, bool module, bool voices, string output, Action<int> progress) {
        var clips = new Dictionary<Role, Clip>();
        string wav = Path.GetTempFileName();
        try {
            var roles = new List<Role>(); var notes = new List<List<Note>>();
            for (int r = 0; r < (int)Role.Off; r++) {
                var list = song.Notes.Where(n => song.Channels[n.Channel].Role == (Role)r).OrderBy(n => n.Start).ToList();
                if (list.Count == 0) continue;
                roles.Add((Role)r); notes.Add(list);
                if (paths[r] != "") clips[(Role)r] = LoadClip(paths[r]);
            }
            if (roles.Count == 0) throw new Exception("Every channel is Off.");
            WriteWav(wav, song, clips, tune, module, voices);
            Encode(song, clips, roles, notes, wav, output, progress);
        } finally {
            foreach (var c in clips.Values) foreach (var b in c.Frames) b.Dispose();
            File.Delete(wav);
        }
    }

    static void Encode(Song song, Dictionary<Role, Clip> clips, List<Role> roles, List<List<Note>> notes, string wav, string output, Action<int> progress) {
        int count = roles.Count, cols = count == 1 ? 1 : count <= 4 ? 2 : 3, rows = (count + cols - 1) / cols;
        var at = new int[count];
        var raw = new byte[W * H * 4];
        var err = new StringBuilder();
        using (var p = Ffmpeg(string.Format("-y -f rawvideo -pix_fmt bgra -s {0}x{1} -r {2} -i - -i \"{3}\" -c:v libx264 -preset veryfast -crf 20 -pix_fmt yuv420p -c:a aac -strict -2 -b:a 192k -shortest \"{4}\"", W, H, Fps, wav, output), true))
        using (var frame = new Bitmap(W, H, PixelFormat.Format32bppArgb))
        using (var g = Graphics.FromImage(frame))
        using (var font = new Font("Segoe UI", 28, FontStyle.Bold)) {
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) err.AppendLine(e.Data); };
            p.Start(); p.BeginErrorReadLine();
            g.InterpolationMode = InterpolationMode.Low;
            int total = (int)Math.Ceiling(song.Duration * Fps);
            try {
                for (int f = 0; f < total; f++) {
                    double t = f / (double)Fps;
                    g.ResetClip(); g.Clear(Color.Black);
                    for (int k = 0; k < count; k++) {
                        var list = notes[k];
                        while (at[k] < list.Count && list[at[k]].Start <= t) at[k]++;
                        if (at[k] == 0) continue;
                        Note n = list[at[k] - 1];
                        double age = t - n.Start;
                        int row = k / cols, inRow = Math.Min(cols, count - row * cols);
                        var cell = new Rectangle((W - inRow * (W / cols)) / 2 + (k % cols) * (W / cols), row * (H / rows), W / cols, H / rows);
                        float zoom = 1;
                        if (roles[k] == Role.Bass) zoom += (float)(0.2 * Math.Exp(-8 * age));
                        if (roles[k] == Role.Arp && (int)(age * 15) % 2 == 1) zoom = 1.12f;
                        var r = RectangleF.Inflate(cell, cell.Width * (zoom - 1) / 2, cell.Height * (zoom - 1) / 2);
                        g.SetClip(cell);
                        bool flip = at[k] % 2 == 0;   // mirror on every other note
                        Clip c;
                        if (clips.TryGetValue(roles[k], out c)) {
                            var img = c.Frames[Math.Min((int)(age * Fps), c.Frames.Count - 1)];
                            float a = flip ? r.Right : r.Left, b = flip ? r.Left : r.Right;
                            g.DrawImage(img, new[] { new PointF(a, r.Top), new PointF(b, r.Top), new PointF(a, r.Bottom) });
                        } else {
                            using (var br = new SolidBrush(Color.FromArgb(60 + n.Pitch * 53 % 180, 60 + n.Pitch * 97 % 180, 160))) g.FillRectangle(br, r);
                            g.DrawString(roles[k].ToString(), font, Brushes.White, cell.X + 20, cell.Y + 20);
                        }
                        int shade = t > n.End + 0.15 ? 120 : 0;
                        int flash = roles[k] == Role.Drum ? Math.Max(0, (int)(160 - age * 1600)) : 0;
                        if (flash > 0 || shade > 0)
                            using (var br = new SolidBrush(flash > 0 ? Color.FromArgb(flash, Color.White) : Color.FromArgb(shade, Color.Black))) g.FillRectangle(br, cell);
                    }
                    g.Flush();
                    var d = frame.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, frame.PixelFormat);
                    Marshal.Copy(d.Scan0, raw, 0, raw.Length); frame.UnlockBits(d);
                    p.StandardInput.BaseStream.Write(raw, 0, raw.Length);
                    if (f % 15 == 0) progress(f * 100 / total);
                }
                p.StandardInput.Close();
            } catch (IOException) { }   // ffmpeg quit early; its message is reported below
            p.WaitForExit();
            if (p.ExitCode != 0) throw new Exception("ffmpeg failed:\n" + err);
        }
    }
}
