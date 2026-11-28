using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 玩家自定义音游曲库。
    /// 目录：&lt;模组目录&gt;\Sounds\RhythmSongs\
    /// 每个曲目 = 音频文件（.mp3/.ogg/.wav）+ 同名谱面文件（.chart.txt）
    ///
    /// 谱面文件格式（纯文本，key=value，一行一条）：
    ///   name=我的曲子
    ///   bpm=150
    ///   offset=0.0
    ///   notes=1.234:0:0:0;1.500:2:0:0;2.000:1:1:0.8
    ///
    /// notes 每段为 time:lane:type:param
    ///   lane 0=D 1=F 2=J 3=K
    ///   type 0=普通 1=长音符(param=秒) 2=连击音符(param=次数)
    ///
    /// 注意：1.7 的 ContentFinder 资源索引在启动时建立，运行中新放进来的文件必须重启游戏才认。
    /// </summary>
    [StaticConstructorOnStartup]
    public static class BinguinRhythmSongs
    {
        public static readonly List<string> LoadedNames = new List<string>();
        public static string FolderPath = "";
        public static string LastResult = "";

        public static readonly List<RhythmChartDef> UserCharts = new List<RhythmChartDef>();

        static BinguinRhythmSongs()
        {
            try
            {
                Scan();
            }
            catch (Exception e)
            {
                LastResult = "扫描失败：" + e.Message;
                Binguin.Helper.BinguinLogUtility.Log("音游曲库扫描失败：" + e,
                    severity: 1, isDebug: false);
            }
        }

        public static string ResolveFolder()
        {
            try
            {
                string asmPath = Assembly.GetExecutingAssembly().Location;
                if (asmPath.NullOrEmpty())
                {
                    return "";
                }
                string asmDir = Path.GetDirectoryName(asmPath);
                if (asmDir.NullOrEmpty())
                {
                    return "";
                }
                string modRoot = Path.GetDirectoryName(asmDir);
                if (modRoot.NullOrEmpty())
                {
                    return "";
                }
                return Path.Combine(Path.Combine(modRoot, "Sounds"), "RhythmSongs");
            }
            catch (Exception)
            {
                return "";
            }
        }

        public static void Rescan()
        {
            Scan();
        }

        private static string Sanitize(string name)
        {
            char[] chars = name.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
                if (!ok)
                {
                    chars[i] = '_';
                }
            }
            return new string(chars);
        }

        private static void Scan()
        {
            LoadedNames.Clear();
            UserCharts.Clear();
            FolderPath = ResolveFolder();
            if (FolderPath.NullOrEmpty() || !Directory.Exists(FolderPath))
            {
                LastResult = "目录不存在：" + FolderPath;
                return;
            }
            string[] files;
            try
            {
                files = Directory.GetFiles(FolderPath, "*.chart.txt");
            }
            catch (Exception e)
            {
                LastResult = "读取目录失败：" + e.Message;
                return;
            }
            int added = 0;
            int skipped = 0;
            for (int i = 0; i < files.Length; i++)
            {
                string full = files[i];
                string fileName = Path.GetFileName(full);
                string baseName = fileName.Substring(0, fileName.Length - ".chart.txt".Length);
                string audioPath = "RhythmSongs/" + baseName;
                // 只检查文件存在，不在这里加载 AudioClip（避免把所有曲子一次性读进内存）
                string audioFile = FindAudioFile(baseName);
                if (audioFile.NullOrEmpty())
                {
                    skipped++;
                    continue;
                }
                string defName = "Binguin_UserRhythm_" + Sanitize(baseName);
                if (DefDatabase<RhythmChartDef>.GetNamedSilentFail(defName) != null)
                {
                    skipped++;
                    continue;
                }
                RhythmChartDef def = ParseChart(full, defName, baseName, audioPath);
                if (def == null)
                {
                    skipped++;
                    continue;
                }
                // duration 留空则由播放时用 clip.length 补
                DefDatabase<RhythmChartDef>.Add(def);
                UserCharts.Add(def);
                LoadedNames.Add(def.label);
                added++;
            }
            LastResult = "已载入 " + added + " 首，跳过 " + skipped + " 首";
            Binguin.Helper.BinguinLogUtility.Log("音游曲库：" + LastResult + "（" + FolderPath + "）",
                isDebug: false);
        }

        /// <summary>没写 level 时按音符密度估算</summary>
        private static int EstimateLevel(string noteData, float duration)
        {
            if (noteData.NullOrEmpty())
            {
                return 1;
            }
            int count = 0;
            int specials = 0;
            float lastTime = 0f;
            string[] parts = noteData.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0)
                {
                    continue;
                }
                count++;
                string[] f = p.Split(':');
                if (f.Length >= 3 && f[2] != "0")
                {
                    specials++;
                }
                float t;
                if (f.Length >= 1 && float.TryParse(f[0], out t) && t > lastTime)
                {
                    lastTime = t;
                }
            }
            if (count == 0)
            {
                return 1;
            }
            if (duration <= 0f)
            {
                duration = lastTime + 1f;
            }
            float nps = count / duration;
            float ratio = specials / (float)count;
            return Mathf.Clamp(Mathf.RoundToInt(nps * 2f + ratio * 3f), 1, 15);
        }

        private static RhythmChartDef ParseChart(string path, string defName, string baseName, string audioPath)
        {
            string[] lines;
            try
            {
                lines = File.ReadAllLines(path);
            }
            catch (Exception e)
            {
                Binguin.Helper.BinguinLogUtility.Log("读取谱面失败 " + path + "：" + e.Message,
                    severity: 1, isDebug: false);
                return null;
            }

            string name = baseName;
            float bpm = 120f;
            float offset = 0f;
            float duration = 0f;
            string noteData = "";
            int level = 0;

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#')
                {
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string val = line.Substring(eq + 1).Trim();
                if (key == "name")
                {
                    name = val;
                }
                else if (key == "bpm")
                {
                    float.TryParse(val, out bpm);
                }
                else if (key == "offset")
                {
                    float.TryParse(val, out offset);
                }
                else if (key == "duration")
                {
                    float.TryParse(val, out duration);
                }
                else if (key == "notes")
                {
                    noteData = val;
                }
                else if (key == "level")
                {
                    int.TryParse(val, out level);
                }
            }
            if (noteData.NullOrEmpty())
            {
                Binguin.Helper.BinguinLogUtility.Log("谱面缺少 notes：" + path, severity: 1, isDebug: false);
                return null;
            }

            RhythmChartDef def = new RhythmChartDef();
            def.defName = defName;
            def.label = name;
            def.audioPath = audioPath;
            def.bpm = bpm;
            def.offset = offset;
            def.duration = duration;
            def.noteData = noteData;
            def.level = Mathf.Clamp(level > 0 ? level : EstimateLevel(noteData, duration), 1, 15);
            def.Parse();
            return def;
        }

        private static string FindAudioFile(string baseName)
        {
            if (FolderPath.NullOrEmpty())
            {
                return "";
            }
            string[] exts = { ".mp3", ".ogg", ".wav" };
            for (int i = 0; i < exts.Length; i++)
            {
                string p = Path.Combine(FolderPath, baseName + exts[i]);
                if (File.Exists(p))
                {
                    return p;
                }
            }
            return "";
        }

        public static void OpenFolder()
        {
            string folder = ResolveFolder();
            if (folder.NullOrEmpty())
            {
                return;
            }
            try
            {
                if (!Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                }
                System.Diagnostics.Process.Start("explorer.exe", "\"" + folder + "\"");
            }
            catch (Exception e)
            {
                Binguin.Helper.BinguinLogUtility.Log("打开曲库目录失败：" + e.Message, severity: 1, isDebug: false);
            }
        }

        /// <summary>按歌分组（同一音频的多个难度归为一首）</summary>
        public static List<RhythmSong> AllSongs()
        {
            List<RhythmSong> list = new List<RhythmSong>();
            Dictionary<string, RhythmSong> map = new Dictionary<string, RhythmSong>();
            foreach (RhythmChartDef def in DefDatabase<RhythmChartDef>.AllDefsListForReading)
            {
                string key = def.audioPath.NullOrEmpty() ? def.defName : def.audioPath;
                RhythmSong song;
                if (!map.TryGetValue(key, out song))
                {
                    song = new RhythmSong();
                    song.AudioPath = key;
                    song.Title = def.label;
                    song.Duration = def.duration;
                    map[key] = song;
                    list.Add(song);
                }
                song.Charts.Add(def);
                if (def.duration > song.Duration)
                {
                    song.Duration = def.duration;
                }
            }
            for (int i = 0; i < list.Count; i++)
            {
                list[i].Charts.Sort(delegate (RhythmChartDef a, RhythmChartDef b)
                {
                    return a.level.CompareTo(b.level);
                });
            }
            list.Sort(delegate (RhythmSong a, RhythmSong b)
            {
                return a.MinLevel.CompareTo(b.MinLevel);
            });
            return list;
        }

        /// <summary>所有可用谱面（内置 Boss 三档 + 玩家自定义）</summary>
        public static List<RhythmChartDef> AllCharts()
        {
            List<RhythmChartDef> list = new List<RhythmChartDef>();
            foreach (RhythmChartDef def in DefDatabase<RhythmChartDef>.AllDefsListForReading)
            {
                list.Add(def);
            }
            list.Sort(delegate(RhythmChartDef a, RhythmChartDef b)
            {
                return string.Compare(a.label, b.label, StringComparison.Ordinal);
            });
            return list;
        }
    }
}
