using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;

namespace RemindAssistant
{
    /// <summary>提示音播放：内置合成音色 + 自定义音频文件</summary>
    internal static class SoundService
    {
        public const string PresetSoft = "soft";
        public const string PresetMarimba = "marimba";
        public const string PresetDing = "ding";
        public const string PresetSystem = "system";
        public const string PresetCustom = "custom";

        public static readonly string[] PresetKeys = new string[]
        {
            PresetSoft, PresetMarimba, PresetDing, PresetSystem, PresetCustom
        };

        public static readonly string[] PresetNames = new string[]
        {
            "柔和铃声（默认）", "清脆木琴", "清亮叮咚", "系统提示音", "自定义文件…"
        };

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int mciSendString(string command, string returnString, int returnLength, IntPtr hwndCallback);

        private const string MciAlias = "RemindAssistantSound";

        private static readonly Dictionary<string, byte[]> _wavCache = new Dictionary<string, byte[]>();
        private static SoundPlayer _player;
        private static MemoryStream _wavStream;
        private static bool _mciOpened;

        /// <summary>播放指定音色/文件；自定义文件不可用时回退到默认柔和铃声并返回 false</summary>
        public static bool Play(string preset, string file)
        {
            StopAll();
            if (string.IsNullOrEmpty(preset)) preset = PresetSoft;
            if (preset == PresetCustom)
            {
                if (TryPlayFile(file)) return true;
                PlayBuiltIn(PresetSoft);
                return false;
            }
            PlayBuiltIn(preset);
            return true;
        }

        private static void StopAll()
        {
            if (_player != null)
            {
                try { _player.Stop(); } catch { }
                try { _player.Dispose(); } catch { }
                _player = null;
            }
            if (_wavStream != null)
            {
                try { _wavStream.Dispose(); } catch { }
                _wavStream = null;
            }
            if (_mciOpened)
            {
                try { mciSendString("close " + MciAlias, null, 0, IntPtr.Zero); } catch { }
                _mciOpened = false;
            }
        }

        private static void PlayBuiltIn(string preset)
        {
            if (preset == PresetSystem)
            {
                SystemSounds.Asterisk.Play();
                return;
            }
            if (preset != PresetMarimba && preset != PresetDing) preset = PresetSoft;
            byte[] wav;
            if (!_wavCache.TryGetValue(preset, out wav))
            {
                wav = BuildWav(preset);
                _wavCache[preset] = wav;
            }
            _wavStream = new MemoryStream(wav);
            _player = new SoundPlayer(_wavStream);
            try { _player.Play(); }
            catch { PlayBuiltIn(PresetSystem); }
        }

        private static bool TryPlayFile(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return false;
            string ext = (Path.GetExtension(file) ?? "").ToLowerInvariant();
            if (ext == ".wav")
            {
                try
                {
                    _player = new SoundPlayer(file);
                    _player.Play();
                    return true;
                }
                catch
                {
                    return false;
                }
            }
            // 非 wav（mp3/wma 等）交给系统 MCI 解码播放
            try
            {
                string openCmd = "open \"" + file + "\" alias " + MciAlias;
                if (mciSendString(openCmd, null, 0, IntPtr.Zero) != 0) return false;
                if (mciSendString("play " + MciAlias, null, 0, IntPtr.Zero) != 0)
                {
                    mciSendString("close " + MciAlias, null, 0, IntPtr.Zero);
                    return false;
                }
                _mciOpened = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>合成内置提示音（44.1kHz 16bit 单声道 WAV 字节）</summary>
        private static byte[] BuildWav(string preset)
        {
            // 每项：频率 Hz、起始秒、持续秒、音量
            double[][] notes;
            if (preset == PresetMarimba)
            {
                notes = new double[][]
                {
                    new double[] { 659.25, 0.00, 0.42, 0.52 },
                    new double[] { 783.99, 0.11, 0.45, 0.48 },
                    new double[] { 987.77, 0.22, 0.72, 0.50 }
                };
            }
            else if (preset == PresetDing)
            {
                notes = new double[][]
                {
                    new double[] { 1318.51, 0.00, 0.42, 0.42 },
                    new double[] { 1046.50, 0.17, 0.85, 0.50 }
                };
            }
            else
            {
                // 柔和铃声：E5 → A5，衰减更慢、高次谐波更少
                notes = new double[][]
                {
                    new double[] { 659.25, 0.00, 0.55, 0.46 },
                    new double[] { 880.00, 0.14, 0.90, 0.44 }
                };
            }

            int sampleRate = 44100;
            double total = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                double end = notes[i][1] + notes[i][2];
                if (end > total) total = end;
            }
            int count = (int)(total * sampleRate) + 1;
            double[] buf = new double[count];
            double peak = 0;
            for (int i = 0; i < notes.Length; i++)
            {
                double freq = notes[i][0], start = notes[i][1], dur = notes[i][2], amp = notes[i][3];
                int s0 = (int)(start * sampleRate);
                int s1 = Math.Min(count, s0 + (int)(dur * sampleRate));
                for (int s = s0; s < s1; s++)
                {
                    double lt = (s - s0) / (double)sampleRate;
                    double attack = Math.Min(1.0, lt / 0.006);
                    double decay = Math.Exp(-3.6 * lt / dur);
                    double phase = 2.0 * Math.PI * freq * lt;
                    double w = Math.Sin(phase)
                             + 0.24 * Math.Sin(2.0 * phase) * Math.Exp(-9.0 * lt)
                             + 0.08 * Math.Sin(3.0 * phase) * Math.Exp(-14.0 * lt);
                    double v = amp * attack * decay * w;
                    buf[s] += v;
                    if (Math.Abs(buf[s]) > peak) peak = Math.Abs(buf[s]);
                }
            }
            double gain = peak > 0.0001 ? 0.82 / peak : 1.0;
            int fade = Math.Min(count, sampleRate / 50);
            byte[] pcm = new byte[count * 2];
            for (int i = 0; i < count; i++)
            {
                double v = buf[i] * gain;
                if (i >= count - fade)
                {
                    double k = (count - i) / (double)fade;
                    v *= k;
                }
                short pcmVal = (short)Math.Round(Math.Max(-1.0, Math.Min(1.0, v)) * 32767.0);
                pcm[i * 2] = (byte)(pcmVal & 0xFF);
                pcm[i * 2 + 1] = (byte)((pcmVal >> 8) & 0xFF);
            }

            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + pcm.Length);
                bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(pcm.Length);
                bw.Write(pcm);
                return ms.ToArray();
            }
        }
    }
}
