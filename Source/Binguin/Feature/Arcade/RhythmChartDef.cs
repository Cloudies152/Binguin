using System.Collections.Generic;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>音游单个音符</summary>
    public class RhythmNote
    {
        public float Time;
        public int Lane;
        public bool Hit;
        public int Grade;   // 0=未判定 1=Perfect 2=Great 3=Good 4=Miss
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
                int colon = p.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }
                float t;
                int lane;
                if (!float.TryParse(p.Substring(0, colon), out t))
                {
                    continue;
                }
                if (!int.TryParse(p.Substring(colon + 1), out lane))
                {
                    continue;
                }
                if (lane < 0 || lane > 3)
                {
                    continue;
                }
                RhythmNote n = new RhythmNote();
                n.Time = t;
                n.Lane = lane;
                notes.Add(n);
            }
            notes.Sort(delegate(RhythmNote a, RhythmNote b) { return a.Time.CompareTo(b.Time); });
        }
    }
}
