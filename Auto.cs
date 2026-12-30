using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

// Picks, trims and tunes source clips, or generates stand-ins with ffmpeg.
// Array order everywhere: Lead, Chord, Arp, Bass, Drum.
public static class Auto {
    public class Info { public string Path; public double Onset, Freq, Noise, Sustain; }

    static byte[] Ffmpeg(string args) {
        var p = new Process();
        p.StartInfo = new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe"), "-v error " + args) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using (p) {
            p.Start(); p.BeginErrorReadLine();
            var ms = new MemoryStream(); p.StandardOutput.BaseStream.CopyTo(ms);
            p.WaitForExit(); return ms.ToArray();
        }
    }

    static string Temp() {
        return Path.Combine(Path.GetTempPath(), "mod2ytpmv_" + Guid.NewGuid().ToString("N") + ".mp4");
    }

    static Info Analyse(string path) {
        byte[] raw = Ffmpeg(string.Format("-i \"{0}\" -t 5 -vn -ac 1 -ar 44100 -f s16le -", path));
        var s = new short[raw.Length / 2];
        Buffer.BlockCopy(raw, 0, s, 0, s.Length * 2);
        var info = new Info { Path = path };
        int start = Array.FindIndex(s, v => v > 1000 || v < -1000);
        if (start < 0) return info;
        info.Onset = start / 44100.0;
        info.Sustain = s.Skip(start).Count(v => v > 1000 || v < -1000) / 44100.0;
        int from = start + 2205;
        const int Win = 4096, MaxLag = 1100;
        if (from + Win + MaxLag >= s.Length) from = start;
        if (from + Win + MaxLag >= s.Length) return info;
        int cross = 0;
        for (int i = from + 1; i < from + Win; i++) if ((s[i] < 0) != (s[i - 1] < 0)) cross++;
        info.Noise = cross / (double)Win;
        // normalised autocorrelation: the first strong peak is the pitch
        var corr = new double[MaxLag];
        for (int lag = 30; lag < MaxLag; lag++) {
            double ab = 0, aa = 0, bb = 0;
            for (int i = from; i < from + Win; i++) {
                double a = s[i], b = s[i + lag];
                ab += a * b; aa += a * a; bb += b * b;
            }
            corr[lag] = ab / Math.Sqrt(aa * bb + 1);
        }
        double best = corr.Max();
        if (best < 0.5) return info;
        int k = 31;
        while (k < MaxLag - 1 && !(corr[k] > 0.9 * best && corr[k] >= corr[k - 1] && corr[k] >= corr[k + 1])) k++;
        if (k < MaxLag - 1) info.Freq = 44100.0 / k;
        return info;
    }

    // Semitones that move the detected note to the nearest C.
    static int Tune(double freq) {
        if (freq <= 0) return 0;
        int midi = (int)Math.Round(69 + 12 * Math.Log(freq / 440, 2));
        int d = (12 - midi % 12) % 12;
        return d > 6 ? d - 12 : d;
    }

    public static void FromFolder(string folder, string[] paths, int[] tunes) {
        var types = new[] { ".mp4", ".avi", ".mkv", ".mov", ".wmv", ".webm" };
        var all = Directory.GetFiles(folder).Where(f => types.Contains(Path.GetExtension(f).ToLower())).Take(40).Select(Analyse).ToList();
        if (all.Count == 0) throw new Exception("No video files in that folder.");
        string[][] keys = { new[] { "lead" }, new[] { "chord", "pad" }, new[] { "arp" }, new[] { "bass" }, new[] { "drum", "kick", "snare", "hit" } };
        var picked = new Info[5];
        for (int r = 0; r < 5; r++)
            picked[r] = all.FirstOrDefault(i => keys[r].Any(k => Path.GetFileName(i.Path).ToLower().Contains(k)));
        // Unnamed parts are judged by sound, reusing a file only when none are left.
        foreach (int r in new[] { 4, 3, 0, 1, 2 }) {
            if (picked[r] != null) continue;
            var free = all.Where(i => !picked.Contains(i)).ToList();
            if (free.Count == 0) free = all;
            if (r == 4) picked[r] = free.OrderByDescending(i => i.Noise - (i.Freq > 0 ? 0.5 : 0)).First();
            else if (r == 3) picked[r] = free.OrderBy(i => i.Freq > 0 ? i.Freq : 100000).First();
            else if (r == 0) picked[r] = free.OrderByDescending(i => i.Freq).First();
            else picked[r] = free.OrderByDescending(i => i.Sustain).First();
        }
        for (int r = 0; r < 5; r++) {
            paths[r] = picked[r].Path;
            tunes[r] = r == 4 ? 0 : Tune(picked[r].Freq);
            if (picked[r].Onset < 0.03) continue;
            string cut = Temp();
            Ffmpeg(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "-y -ss {0:0.000} -i \"{1}\" -t 2 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac -strict -2 \"{2}\"", picked[r].Onset, picked[r].Path, cut));
            if (File.Exists(cut)) paths[r] = cut;
        }
    }

    public static void Visuals(string[] paths, int[] tunes) {
        string[] video = { "testsrc2=", "mandelbrot=", "life=mold=10:ratio=0.1:life_color=#00ff00:death_color=#c83232:", "smptebars=", "rgbtestsrc=" };
        for (int r = 0; r < 5; r++) {
            string audio = r == 4 ? "anoisesrc=r=44100:d=0.2" : "sine=frequency=261.63:sample_rate=44100:duration=2";
            string fade = r == 4 ? "afade=t=out:st=0:d=0.2" : "afade=t=out:st=0.5:d=1.5,volume=4";
            string file = Temp();
            Ffmpeg(string.Format("-y -f lavfi -i \"{0}s=640x360:r=30\" -f lavfi -i \"{1}\" -t 2 -af \"{2}\" -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac -strict -2 \"{3}\"", video[r], audio, fade, file));
            if (!File.Exists(file)) throw new Exception("ffmpeg could not generate visuals.");
            paths[r] = file; tunes[r] = 0;
        }
    }
}
