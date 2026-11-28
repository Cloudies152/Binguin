using System.Collections.Generic;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>音游单个音符</summary>
    public class RhythmNote
    {
        public float Time;
        public int Lane;
        /// <summary>0=普通 1=长音符 2=连击音符</summary>
        public int Type;
        /// <summary>长音符=持续秒数；连击音符=需要敲击次数</summary>
        public float Param;

        public bool Hit;        // 头部已判定
        public int Grade;       // 0=未判定 1=Perfect 2=Great 3=Good 4=Miss

        // 长音符 / 连击音符的进行中状态
        public bool Active;
        public float EndTime;
        public int RollNeed;
        public int RollGot;
    }

    /// <summary>
    /// 音游谱面 Def。
    /// noteData 格式："时间:轨道;时间:轨道;..."，轨道 0=D 1=F 2=J 3=K。
    /// </summary>
    public class RhythmChartDef : Def
    {
        public string audioPath;
        public float bpm = 120f;
        public float offset;
        public float duration = 60f;
        /// <summary>难度等级 1~15</summary>
        public int level = 1;
        /// <summary>热重扫时标记为已失效（DefDatabase 无法真正移除）</summary>
        public bool retired;
        public string noteData;

        private List<RhythmNote> notes;

        public List<RhythmNote> Notes
        {
            get
            {
                if (notes == null)
                {
                    Parse();
                }
                return notes;
            }
        }

        public void Parse()
        {
            notes = new List<RhythmNote>();
            if (noteData.NullOrEmpty())
            {
                return;
            }
            string[] parts = noteData.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                string p = parts[i].Trim();
                if (p.Length == 0)
                {
                    continue;
                }
                string[] f = p.Split(':');
                if (f.Length < 2)
                {
                    continue;
                }
                float t;
                int lane;
                if (!float.TryParse(f[0], out t))
                {
                    continue;
                }
                if (!int.TryParse(f[1], out lane))
                {
                    continue;
                }
                if (lane < 0 || lane > 3)
                {
                    continue;
                }
                int type = 0;
                float param = 0f;
                if (f.Length >= 3)
                {
                    int.TryParse(f[2], out type);
                }
                if (f.Length >= 4)
                {
                    float.TryParse(f[3], out param);
                }
                RhythmNote n = new RhythmNote();
                n.Time = t;
                n.Lane = lane;
                n.Type = type;
                n.Param = param;
                notes.Add(n);
            }
            notes.Sort(delegate(RhythmNote a, RhythmNote b) { return a.Time.CompareTo(b.Time); });
        }
    }
}
