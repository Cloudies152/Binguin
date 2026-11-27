using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 音游：4K 下落式（D / F / J / K，可在 Mod 选项里改键）。
    /// 音频用 AudioSource 播放，判定基于 src.time；窗口关闭时停止播放。
    /// </summary>
    public class Minigame_Rhythm : ArcadeMinigame
    {
        public const string ChartDefName = "Binguin_RhythmChart_Boss";

        private const float PerfectWindow = 0.045f;
        private const float GreatWindow = 0.090f;
        private const float GoodWindow = 0.140f;
        private const float MissWindow = 0.180f;
        private const float ApproachSeconds = 1.9f;
        private const float Volume = 0.85f;

        private readonly List<RhythmNote> notes = new List<RhythmNote>();
        private RhythmChartDef chart;
        private GameObject audioObject;
        private AudioSource audio;
        private float songTime;
        private float lastFlash;
        private string flashText = "";
        private int combo;
        private int maxCombo;
        private int judged;
        private float weightSum;
        private float notePx;

        public override string Key
        {
            get { return "rhythm"; }
        }

        public override string NameKey
        {
            get { return "Binguin_Arcade_Rhythm_Name"; }
        }

        public override string DescKey
        {
            get { return "Binguin_Arcade_Rhythm_Desc"; }
        }

        private static Binguin.Core.BinguinSettings Settings
        {
            get { return Binguin.Core.BinguinMod.Settings; }
        }

        public override void Begin()
        {
            StopAudio();
            notes.Clear();
            combo = 0;
            maxCombo = 0;
            judged = 0;
            weightSum = 0f;
            songTime = 0f;
            lastFlash = -99f;
            flashText = "";
            Score = 0;
            GameOver = false;
            Rewarded = false;

            chart = DefDatabase<RhythmChartDef>.GetNamedSilentFail(ChartDefName);
            if (chart == null)
            {
                Binguin.Helper.BinguinLogUtility.Log(
                    "找不到音游谱面 " + ChartDefName, severity: 2, isDebug: false);
                GameOver = true;
                return;
            }
            List<RhythmNote> src = chart.Notes;
            for (int i = 0; i < src.Count; i++)
            {
                RhythmNote n = new RhythmNote();
                n.Time = src[i].Time;
                n.Lane = src[i].Lane;
                notes.Add(n);
            }
            StartAudio();
        }

        private void StartAudio()
        {
            AudioClip clip = ContentFinder<AudioClip>.Get(chart.audioPath, false);
            if (clip == null)
            {
                Binguin.Helper.BinguinLogUtility.Log(
                    "音游音频加载失败：" + chart.audioPath, severity: 2, isDebug: false);
                GameOver = true;
                return;
            }
            audioObject = new GameObject("BinguinRhythmAudio");
            Object.DontDestroyOnLoad(audioObject);
            audio = audioObject.AddComponent<AudioSource>();
            audio.clip = clip;
            audio.volume = Volume;
            audio.loop = false;
            audio.Play();
        }

        private void StopAudio()
        {
            if (audio != null)
            {
                audio.Stop();
            }
            if (audioObject != null)
            {
                Object.Destroy(audioObject);
            }
            audio = null;
            audioObject = null;
        }

        public override void End()
        {
            StopAudio();
        }

        private int LaneOfKey(KeyCode key)
        {
            Binguin.Core.BinguinSettings s = Settings;
            if (s == null)
            {
                if (key == KeyCode.D) { return 0; }
                if (key == KeyCode.F) { return 1; }
                if (key == KeyCode.J) { return 2; }
                if (key == KeyCode.K) { return 3; }
                return -1;
            }
            if (key == s.rhythmKey0) { return 0; }
            if (key == s.rhythmKey1) { return 1; }
            if (key == s.rhythmKey2) { return 2; }
            if (key == s.rhythmKey3) { return 3; }
            return -1;
        }

        private KeyCode KeyOfLane(int lane)
        {
            Binguin.Core.BinguinSettings s = Settings;
            if (s == null)
            {
                return lane == 0 ? KeyCode.D : lane == 1 ? KeyCode.F : lane == 2 ? KeyCode.J : KeyCode.K;
            }
            if (lane == 0) { return s.rhythmKey0; }
            if (lane == 1) { return s.rhythmKey1; }
            if (lane == 2) { return s.rhythmKey2; }
            return s.rhythmKey3;
        }

        public override void KeyDown(KeyCode key)
        {
            if (GameOver)
            {
                return;
            }
            int lane = LaneOfKey(key);
            if (lane < 0)
            {
                return;
            }
            float offset = Settings == null ? 0f : Settings.rhythmOffset;
            float now = songTime + offset;
            float bestDelta = float.MaxValue;
            RhythmNote best = null;
            for (int i = 0; i < notes.Count; i++)
            {
                RhythmNote n = notes[i];
                if (n.Hit || n.Lane != lane)
                {
                    continue;
                }
                float d = n.Time - now;
                if (d > GoodWindow)
                {
                    break;
                }
                if (Mathf.Abs(d) <= GoodWindow && Mathf.Abs(d) < Mathf.Abs(bestDelta))
                {
                    bestDelta = d;
                    best = n;
                }
            }
            if (best == null)
            {
                return;
            }
            best.Hit = true;
            judged++;
            float abs = Mathf.Abs(bestDelta);
            if (abs <= PerfectWindow)
            {
                best.Grade = 1;
                weightSum += 1f;
                combo++;
                Score += 300 + Mathf.Min(combo, 100) * 2;
                Flash("PERFECT", new Color(0.55f, 1f, 0.85f));
            }
            else if (abs <= GreatWindow)
            {
                best.Grade = 2;
                weightSum += 0.7f;
                combo++;
                Score += 200 + Mathf.Min(combo, 100);
                Flash("GREAT", new Color(0.6f, 0.85f, 1f));
            }
            else
            {
                best.Grade = 3;
                weightSum += 0.4f;
                combo++;
                Score += 100;
                Flash("GOOD", new Color(1f, 0.92f, 0.55f));
            }
            if (combo > maxCombo)
            {
                maxCombo = combo;
            }
        }

        private void Flash(string text, Color color)
        {
            flashText = text;
            lastFlash = Time.realtimeSinceStartup;
        }

        private void Miss(RhythmNote n)
        {
            n.Hit = true;
            n.Grade = 4;
            judged++;
            combo = 0;
            Flash("MISS", new Color(1f, 0.45f, 0.45f));
        }

        public override void Update(float dt, Rect area)
        {
            if (GameOver || chart == null || audio == null)
            {
                return;
            }
            songTime = audio.time;
            float offset = Settings == null ? 0f : Settings.rhythmOffset;
            float now = songTime + offset;

            for (int i = 0; i < notes.Count; i++)
            {
                RhythmNote n = notes[i];
                if (!n.Hit && now - n.Time > MissWindow)
                {
                    Miss(n);
                }
            }

            if (songTime >= chart.duration - 0.05f || !audio.isPlaying && songTime > 0.5f)
            {
                Finish();
            }
        }

        private void Finish()
        {
            GameOver = true;
            StopAudio();
        }

        public override void Draw(Rect area)
        {
            // 背景
            Fill(new Rect(area.x, area.y, area.width, area.height), new Color(0.05f, 0.07f, 0.11f));
            float laneW = area.width / 4f;
            for (int i = 0; i < 4; i++)
            {
                if (i % 2 == 0)
                {
                    Fill(new Rect(area.x + i * laneW, area.y, laneW, area.height), new Color(0.07f, 0.10f, 0.15f));
                }
                Fill(new Rect(area.x + i * laneW, area.y, 1f, area.height), new Color(0.16f, 0.22f, 0.30f));
            }

            float hitY = area.y + area.height * 0.84f;
            Fill(new Rect(area.x, hitY, area.width, 2f), new Color(0.55f, 0.9f, 1f));

            if (chart == null || GameOver && notes.Count == 0)
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(area, "Binguin_Arcade_Rhythm_Missing".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            float offset = Settings == null ? 0f : Settings.rhythmOffset;
            float speed = Settings == null ? 1f : Mathf.Clamp(Settings.rhythmSpeed, 0.6f, 2.4f);
            float approach = ApproachSeconds / speed;
            notePx = (hitY - area.y) / approach;

            // 音符
            for (int i = 0; i < notes.Count; i++)
            {
                RhythmNote n = notes[i];
                if (n.Hit)
                {
                    continue;
                }
                float d = (n.Time - offset) - songTime;
                if (d > approach || d < -0.25f)
                {
                    continue;
                }
                float y = hitY - d * notePx;
                float h = Mathf.Max(8f, area.height * 0.022f);
                Rect r = new Rect(area.x + n.Lane * laneW + laneW * 0.12f, y - h / 2f,
                    laneW * 0.76f, h);
                Fill(r, LaneColor(n.Lane));
            }

            // 轨道按键提示
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.MiddleCenter;
            for (int i = 0; i < 4; i++)
            {
                Rect kr = new Rect(area.x + i * laneW, hitY + 6f, laneW, 22f);
                GUI.color = LaneColor(i);
                Widgets.Label(kr, KeyOfLane(i).ToString());
            }
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;

            // 判定闪烁
            if (!flashText.NullOrEmpty() && Time.realtimeSinceStartup - lastFlash < 0.45f)
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = new Color(1f, 1f, 1f, 1f - (Time.realtimeSinceStartup - lastFlash) / 0.45f);
                Widgets.Label(new Rect(area.x, hitY - 90f, area.width, 30f), flashText);
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
            }

            // 顶部信息
            Text.Font = GameFont.Small;
            float acc = judged == 0 ? 100f : weightSum / judged * 100f;
            GUI.color = new Color(0.9f, 0.95f, 1f);
            Widgets.Label(new Rect(area.x + 8f, area.y + 4f, area.width - 16f, 20f),
                "Binguin_Arcade_Rhythm_Hud".Translate(Score.ToString(), combo.ToString(), acc.ToString("0.0")));

            // 进度条
            float prog = chart.duration <= 0f ? 0f : Mathf.Clamp01(songTime / chart.duration);
            Fill(new Rect(area.x, area.y + 26f, area.width, 3f), new Color(0.15f, 0.2f, 0.26f));
            Fill(new Rect(area.x, area.y + 26f, area.width * prog, 3f), new Color(0.4f, 0.85f, 1f));
            GUI.color = Color.white;

            if (GameOver)
            {
                Rect over = new Rect(area.x + area.width * 0.15f, area.y + area.height * 0.35f,
                    area.width * 0.7f, 96f);
                Fill(over, new Color(0f, 0f, 0f, 0.78f));
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(over, "Binguin_Arcade_Rhythm_Result".Translate(
                    Score.ToString(), acc.ToString("0.0"), maxCombo.ToString()));
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }
        }

        private static Color LaneColor(int lane)
        {
            switch (lane)
            {
                case 0: return new Color(0.45f, 0.85f, 1f);
                case 1: return new Color(0.55f, 1f, 0.7f);
                case 2: return new Color(1f, 0.85f, 0.45f);
                default: return new Color(1f, 0.55f, 0.75f);
            }
        }
    }
}
