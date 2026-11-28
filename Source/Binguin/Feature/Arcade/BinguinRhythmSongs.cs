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
    /// 音游曲库（运行时加载，不依赖 XML Def）。
    /// 目录：&lt;模组目录&gt;\Sounds\RhythmSongs\
    /// 每个曲目 = 同名音频 + 谱面 .chart.txt
    ///
    /// 谱面格式：
    ///   name=曲名（可以带「（简单）」这样的难度后缀）
    ///   audio=Arcade/Binguin_RhythmBoss      ← 可选：指向 Sounds 下的音频（相对路径）
    ///   bpm=150 / offset=0 / duration=100 / level=8
    ///   notes=时间:轨道:类型:参数;...
    ///
    /// 注意：音频索引在启动时建立，新加的音频要重启游戏。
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

        public static string ModRoot()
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
                return Path.GetDirectoryName(asmDir) ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        public static string ResolveFolder()
        {
            string root = ModRoot();
            if (root.NullOrEmpty())
            {
                return "";
            }
            return Path.Combine(Path.Combine(root, "Sounds"), "RhythmSongs");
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

        /// <summary>把 "Arcade/xxx" 这样的相对路径解析成 Sounds 下的实际文件</summary>
        public static string FindAudio(string relPath)
        {
            string root = ModRoot();
            if (root.NullOrEmpty() || relPath.NullOrEmpty())
            {
                return "";
            }
            string sounds = Path.Combine(root, "Sounds");
            string[] exts = { ".mp3", ".ogg", ".wav" };
            for (int i = 0; i < exts.Length; i++)
            {
                string p = Path.Combine(sounds, relPath + exts[i]);
                if (File.Exists(p))
                {
                    return p;
                }
            }
            return "";
        }

        private static void Scan()
        {
            // DefDatabase 无法移除运行时 Def：先把旧的全部标记失效，
            // 扫描时命中的会原地更新并复活，没命中的就保持失效（= 已删除）
            for (int i = 0; i < UserCharts.Count; i++)
            {
                if (UserCharts[i] != null)
                {
                    UserCharts[i].retired = true;
                }
            }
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
                string defName = "Binguin_Rhythm_" + Sanitize(baseName);
                RhythmChartDef existing = DefDatabase<RhythmChartDef>.GetNamedSilentFail(defName);
                RhythmChartDef def;
                if (existing != null)
                {
                    def = RefreshChart(existing, full, baseName);
                    if (def == null)
                    {
                        skipped++;
                        continue;
                    }
                }
                else
                {
                    def = ParseChart(full, defName, baseName);
                }
                if (def == null)
                {
                    skipped++;
                    continue;
                }
                DefDatabase<RhythmChartDef>.Add(def);
                UserCharts.Add(def);
                LoadedNames.Add(def.label);
                added++;
            }
            LastResult = "已载入 " + added + " 首，跳过 " + skipped + " 首";
            Binguin.Helper.BinguinLogUtility.Log("音游曲库：" + LastResult + "（" + FolderPath + "）",
                isDebug: false);
        }

        /// <summary>把磁盘上的新内容刷进已有 Def（热重扫用）</summary>
        private static RhythmChartDef RefreshChart(RhythmChartDef target, string path, string baseName)
        {
            RhythmChartDef fresh = ParseChart(path, target.defName, baseName);
            if (fresh == null)
            {
                return null;
            }
            target.label = fresh.label;
            target.audioPath = fresh.audioPath;
            target.bpm = fresh.bpm;
            target.offset = fresh.offset;
            target.duration = fresh.duration;
            target.noteData = fresh.noteData;
            target.Notes.Clear();
            for (int i = 0; i < fresh.Notes.Count; i++)
            {
                target.Notes.Add(fresh.Notes[i]);
            }
            target.level = fresh.level;
            target.retired = false;
            return target;
        }

        private static RhythmChartDef ParseChart(string path, string defName, string baseName)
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
            string audioRel = "RhythmSongs/" + baseName;
            float bpm = 120f;
            float offset = 0f;
            float duration = 0f;
            int level = 0;
            string noteData = "";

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
                if (key == "name") { name = val; }
                else if (key == "audio") { audioRel = val; }
                else if (key == "bpm") { float.TryParse(val, out bpm); }
                else if (key == "offset") { float.TryParse(val, out offset); }
                else if (key == "duration") { float.TryParse(val, out duration); }
                else if (key == "level") { int.TryParse(val, out level); }
                else if (key == "notes") { noteData = val; }
            }

            if (noteData.NullOrEmpty())
            {
                Binguin.Helper.BinguinLogUtility.Log("谱面缺少 notes：" + path, severity: 1, isDebug: false);
                return null;
            }
            string audioFile = FindAudio(audioRel);
            if (audioFile.NullOrEmpty())
            {
                Binguin.Helper.BinguinLogUtility.Log(
                    "谱面对应的音频不存在：" + audioRel + "（谱面 " + path + "）",
                    severity: 1, isDebug: false);
                return null;
            }

            RhythmChartDef def = new RhythmChartDef();
            def.defName = defName;
            def.label = name;
            def.audioPath = audioRel;
            def.bpm = bpm;
            def.offset = offset;
            def.duration = duration;
            def.noteData = noteData;
            def.Parse();
            def.level = Mathf.Clamp(level > 0 ? level : EstimateLevel(noteData, duration), 1, 15);
            return def;
        }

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
                if (def.retired)
                {
                    continue;
                }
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

        public static List<RhythmChartDef> AllCharts()
        {
            List<RhythmChartDef> list = new List<RhythmChartDef>();
            foreach (RhythmChartDef def in DefDatabase<RhythmChartDef>.AllDefsListForReading)
            {
                if (!def.retired)
                {
                    list.Add(def);
                }
            }
            list.Sort(delegate (RhythmChartDef a, RhythmChartDef b)
            {
                return string.Compare(a.label, b.label, StringComparison.Ordinal);
            });
            return list;
        }
    }
}
