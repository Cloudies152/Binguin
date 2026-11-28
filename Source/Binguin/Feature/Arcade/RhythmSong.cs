using System.Collections.Generic;
using System.Text;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>一首歌（可包含多个难度谱面）</summary>
    public class RhythmSong
    {
        public string AudioPath;
        public string Title;
        public float Duration;
        public readonly List<RhythmChartDef> Charts = new List<RhythmChartDef>();

        public int MinLevel
        {
            get
            {
                int v = 99;
                for (int i = 0; i < Charts.Count; i++)
                {
                    if (Charts[i].level < v)
                    {
                        v = Charts[i].level;
                    }
                }
                return v == 99 ? 1 : v;
            }
        }

        public int MaxLevel
        {
            get
            {
                int v = 1;
                for (int i = 0; i < Charts.Count; i++)
                {
                    if (Charts[i].level > v)
                    {
                        v = Charts[i].level;
                    }
                }
                return v;
            }
        }

        /// <summary>难度名（从谱面标签里取括号内容，没有就是「自定义」）</summary>
        public string DifficultyName(RhythmChartDef def)
        {
            string label = def.label ?? "";
            int a = label.LastIndexOf('（');
            int b = label.LastIndexOf('(');
            int start = a > b ? a : b;
            if (start >= 0 && start < label.Length - 1)
            {
                int end = label.IndexOf(a > b ? '）' : ')', start);
                if (end > start + 1)
                {
                    return label.Substring(start + 1, end - start - 1);
                }
            }
            return "自定义";
        }

        /// <summary>去掉括号后的歌名</summary>
        public string CleanTitle()
        {
            string label = Charts.Count > 0 ? Charts[0].label : Title;
            int a = label.LastIndexOf('（');
            int b = label.LastIndexOf('(');
            int start = a > b ? a : b;
            if (start > 0)
            {
                return label.Substring(0, start).Trim();
            }
            return label;
        }
    }
}
