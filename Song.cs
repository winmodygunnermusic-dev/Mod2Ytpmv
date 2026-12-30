using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

public enum Role { Lead, Chord, Arp, Bass, Drum, Off }

public class Note {
    public double Start, End; public int Channel, Pitch, Instr, ArpX, ArpY;
}
public class Channel {
    public Role Role = Role.Off; public int Count; public string Names = "";
}
public class Song {
    public const int Rate = 44100;
    public List<Note> Notes = new List<Note>();
    public Channel[] Channels;
    public short[] Audio;
    public double Duration { get { return Audio.Length / 2.0 / Rate; } }

    const string Dll = "libopenmpt.dll";
    const CallingConvention C = CallingConvention.Cdecl;
    [DllImport(Dll, CallingConvention = C)] static extern IntPtr openmpt_module_create_from_memory2(byte[] data, UIntPtr size, IntPtr log, IntPtr logUser, IntPtr err, IntPtr errUser, IntPtr code, IntPtr msg, IntPtr ctls);
    [DllImport(Dll, CallingConvention = C)] static extern void openmpt_module_destroy(IntPtr m);
    [DllImport(Dll, CallingConvention = C)] static extern UIntPtr openmpt_module_read_interleaved_stereo(IntPtr m, int rate, UIntPtr frames, short[] buf);
    [DllImport(Dll, CallingConvention = C)] static extern int openmpt_module_get_num_channels(IntPtr m);
    [DllImport(Dll, CallingConvention = C)] static extern int openmpt_module_get_num_instruments(IntPtr m);
    [DllImport(Dll, CallingConvention = C)] static extern int openmpt_module_get_current_order(IntPtr m);
    [DllImport(Dll, CallingConvention = C)] static extern int openmpt_module_get_current_pattern(IntPtr m);
    [DllImport(Dll, CallingConvention = C)] static extern int openmpt_module_get_current_row(IntPtr m);
    [DllImport(Dll, CallingConvention = C)] static extern byte openmpt_module_get_pattern_row_channel_command(IntPtr m, int pat, int row, int ch, int cmd);
    [DllImport(Dll, CallingConvention = C)] static extern IntPtr openmpt_module_format_pattern_row_channel_command(IntPtr m, int pat, int row, int ch, int cmd);
    [DllImport(Dll, CallingConvention = C)] static extern IntPtr openmpt_module_get_instrument_name(IntPtr m, int i);
    [DllImport(Dll, CallingConvention = C)] static extern IntPtr openmpt_module_get_sample_name(IntPtr m, int i);
    [DllImport(Dll, CallingConvention = C)] static extern void openmpt_free_string(IntPtr s);

    static string Str(IntPtr p) {
        if (p == IntPtr.Zero) return "";
        string s = Marshal.PtrToStringAnsi(p); openmpt_free_string(p); return s;
    }

    public static Song Load(string path) {
        byte[] data = File.ReadAllBytes(path);
        IntPtr m = openmpt_module_create_from_memory2(data, (UIntPtr)data.Length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (m == IntPtr.Zero) throw new Exception("libopenmpt cannot read this module.");
        try {
            string ext = Path.GetExtension(path).ToLower();
            bool it = ext == ".it" || ext == ".s3m" || ext == ".mptm";
            var song = new Song();
            int n = openmpt_module_get_num_channels(m);
            song.Channels = new Channel[n];
            var open = new Note[n];
            var lastInstr = new int[n];
            var pcm = new List<short>();
            var buf = new short[256];
            int lastOrder = -1, lastRow = -1;
            while (pcm.Count < Rate * 2 * 1200) {   // 20 minute limit
                double t = pcm.Count / 2.0 / Rate;
                int got = (int)openmpt_module_read_interleaved_stereo(m, Rate, (UIntPtr)128, buf);
                if (got == 0) break;
                for (int i = 0; i < got * 2; i++) pcm.Add(buf[i]);
                int order = openmpt_module_get_current_order(m), row = openmpt_module_get_current_row(m);
                if (order == lastOrder && row == lastRow) continue;
                lastOrder = order; lastRow = row;
                int pat = openmpt_module_get_current_pattern(m);
                for (int c = 0; c < n; c++) {
                    int note = openmpt_module_get_pattern_row_channel_command(m, pat, row, c, 0);
                    int ins = openmpt_module_get_pattern_row_channel_command(m, pat, row, c, 1);
                    int param = openmpt_module_get_pattern_row_channel_command(m, pat, row, c, 5);
                    string fx = Str(openmpt_module_format_pattern_row_channel_command(m, pat, row, c, 3)).Trim();
                    if (ins > 0) lastInstr[c] = ins;
                    bool slide = it ? (fx == "G" || fx == "L") : (fx == "3" || fx == "5");
                    if (note >= 1 && note <= 120 && !(slide && open[c] != null)) {
                        if (open[c] != null) open[c].End = t;
                        open[c] = new Note { Start = t, End = -1, Channel = c, Pitch = note, Instr = lastInstr[c] };
                        song.Notes.Add(open[c]);
                    } else if (note > 120 && open[c] != null) { open[c].End = t; open[c] = null; }
                    if (open[c] != null && fx == (it ? "J" : "0") && param != 0) { open[c].ArpX = param >> 4; open[c].ArpY = param & 15; }
                }
            }
            song.Audio = pcm.ToArray();
            foreach (var x in song.Notes) if (x.End < 0) x.End = song.Duration;
            song.Guess(m);
            return song;
        } finally { openmpt_module_destroy(m); }
    }

    // First guess at what each channel plays. The person can override it in the grid.
    void Guess(IntPtr m) {
        bool hasIns = openmpt_module_get_num_instruments(m) > 0;
        var drum = new Regex(@"kick|snare|hat|drum|clap|perc|cym|crash|\btom|\bbd\b|\bsd\b", RegexOptions.IgnoreCase);
        for (int c = 0; c < Channels.Length; c++) {
            var ch = Channels[c] = new Channel();
            var list = Notes.Where(x => x.Channel == c).ToList();
            ch.Count = list.Count;
            if (list.Count == 0) continue;
            Func<int, string> name = i => i < 1 ? "" : Str(hasIns ? openmpt_module_get_instrument_name(m, i - 1) : openmpt_module_get_sample_name(m, i - 1));
            var names = list.Select(x => x.Instr).Distinct().ToDictionary(i => i, name);
            ch.Names = string.Join(", ", names.Values.Where(s => s.Trim() != "").Take(3).ToArray());
            var pitches = list.Select(x => x.Pitch).OrderBy(p => p).ToList();
            if (list.Count(x => drum.IsMatch(names[x.Instr])) * 2 > list.Count || (names.Count >= 2 && pitches.Distinct().Count() <= 2)) ch.Role = Role.Drum;
            else if (list.Count(x => x.ArpX + x.ArpY > 0) * 10 > list.Count * 3) ch.Role = Role.Arp;
            else if (pitches[pitches.Count / 2] < 49) ch.Role = Role.Bass;
            else if (list.Average(x => x.End - x.Start) > 1.5) ch.Role = Role.Chord;
            else ch.Role = Role.Lead;
        }
    }
}
