using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 音游：4K 下落式（默认 D / F / J / K，可在 Mod 选项里改键）。
    /// 三种音符：
    ///   普通 —— 按一下
    ///   长音符 —— 按住直到尾巴经过判定线，提前松手算 MISS
    ///   连击音符 —— 连按指定次数
    /// 音频用 AudioSource 播放，判定基于 audio.time；关闭窗口停止播放。
    /// </summary>
    public class Minigame_Rhythm : ArcadeMinigame
    {
        public const string ChartDefName = "Binguin_RhythmChart_Boss_Normal";

        private const float PerfectWindow = 0.045f;
        private const float GreatWindow = 0.090f;
        private const float GoodWindow = 0.140f;
        private const float MissWindow = 0.180f;
        private const float ApproachSeconds = 1.9f;
        private const float Volume = 0.85f;
        private const float RollInterval = 0.25f;   // 每次连击给的窗口（放宽，玩家不用拼手速）
        private const float RollMinWindow = 1.10f;  // 连击音符最短总窗口

        private readonly List<RhythmNote> notes = new List<RhythmNote>();
        private readonly string chartOverride;
        private readonly HashSet<KeyCode> held = new HashSet<KeyCode>();
        private RhythmChartDef chart;
        private GameObject audioObject;
        private AudioSource audio;
        private float songTime;
        private float lastFlash;
        private float lastFlashTime;
        private string flashText = "";
        private int combo;
        private int maxCombo;
        private string loadError = "";
        private float chartDuration;
        private int judged;
        private float weightSum;

        public Minigame_Rhythm()
        {
        }

        public Minigame_Rhythm(string chartDefName)
        {
            chartOverride = chartDefName;
        }

        public override string Key
        {
            get { return "rhythm"; }
        }

        public override bool OwnsGameOverScreen
        {
            get { return true; }
        }

        public override string NameKey
        {
            get { return "Binguin_Arcade_Rhythm_Name"; }
        }

        public override string DescKey
        {
            get { return "Binguin_Arcade_Rhythm_Desc"; }
        }

        private static string ChartNameFor(int difficulty)
        {
            // 已改为运行时曲库：没有覆盖谱面时，从第一首歌里按难度挑
            List<RhythmSong> songs = BinguinRhythmSongs.AllSongs();
            if (songs.Count == 0 || songs[0].Charts.Count == 0)
            {
                return "";
            }
            List<RhythmChartDef> charts = songs[0].Charts;
            int idx = Mathf.Clamp(difficulty, 0, charts.Count - 1);
            return charts[idx].defName;
        }

        private static Binguin.Core.BinguinSettings Settings
        {
            get { return Binguin.Core.BinguinMod.Settings; }
        }

        private float Offset
        {
            get { return Settings == null ? 0f : Settings.rhythmOffset; }
        }

        public override void Begin()
        {
            StopAudio();
            held.Clear();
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

            int difficulty = Settings == null ? 1 : Settings.rhythmDifficulty;
            string chartName = chartOverride.NullOrEmpty() ? ChartNameFor(difficulty) : chartOverride;
            chart = chartName.NullOrEmpty() ? null : DefDatabase<RhythmChartDef>.GetNamedSilentFail(chartName);
            if (chart != null && chart.retired)
            {
                chart = null;
            }
            Binguin.Helper.BinguinLogUtility.Log("音游开始：请求谱面 " + (chartName.NullOrEmpty() ? "(空)" : chartName)
                + "，找到=" + (chart != null), isDebug: false);
            if (chart == null)
            {
                loadError = "找不到谱面：" + chartName;
                Binguin.Helper.BinguinLogUtility.Log("找不到音游谱面 " + chartName,
                    severity: 2, isDebug: false);
                GameOver = true;
                return;
            }
            if (chart.Notes.Count == 0)
            {
                loadError = "谱面没有音符：" + chartName;
                Binguin.Helper.BinguinLogUtility.Log(loadError, severity: 1, isDebug: false);
                GameOver = true;
                return;
            }
            List<RhythmNote> src = chart.Notes;
            for (int i = 0; i < src.Count; i++)
            {
                RhythmNote n = new RhythmNote();
                n.Time = src[i].Time;
                n.Lane = src[i].Lane;
                n.Type = src[i].Type;
                n.Param = src[i].Param;
                notes.Add(n);
            }
            StartAudio();
        }

        private void StartAudio()
        {
            AudioClip clip = ContentFinder<AudioClip>.Get(chart.audioPath, false);
            if (clip == null)
            {
                loadError = "音频加载失败：" + chart.audioPath;
                Binguin.Helper.BinguinLogUtility.Log("音游音频加载失败：" + chart.audioPath,
                    severity: 2, isDebug: false);
                GameOver = true;
                return;
            }
            audioObject = new GameObject("BinguinRhythmAudio");
            Object.DontDestroyOnLoad(audioObject);
            // 注意：不要再挂到 Camera.main 下。DDOL 与相机父节点互相冲突，
            // 地图卸载时相机会销毁，音频对象跟着消失，导致音游静默卡死。
            // 时长存实例字段，避免改到 DefDatabase 里的共享 Def
            chartDuration = chart.duration > 0f ? chart.duration : clip.length;
            audio = audioObject.AddComponent<AudioSource>();
            audio.clip = clip;
            audio.volume = Volume;
            audio.loop = false;
            audio.playOnAwake = false;
            audio.spatialBlend = 0f;
            audio.ignoreListenerPause = true;
            audio.bypassEffects = true;
            audio.bypassListenerEffects = true;
            audio.bypassReverbZones = true;
            audio.Play();
            Binguin.Helper.BinguinLogUtility.Log("音游音频播放：" + chart.audioPath
                + "，长度 " + clip.length.ToString("0.0") + "s，音量 " + Volume.ToString("0.00")
                + "，isPlaying=" + audio.isPlaying, isDebug: false);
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

        private float Now
        {
            get { return songTime + Offset; }
        }

        public override void KeyDown(KeyCode key)
        {
            held.Add(key);
            if (GameOver)
            {
                return;
            }
            int lane = LaneOfKey(key);
            if (lane < 0)
            {
                return;
            }

            // 1) 连击音符：正在连打的优先吃这次按键
            for (int i = 0; i < notes.Count; i++)
            {
                RhythmNote n = notes[i];
                if (n.Type != 2 || !n.Active || n.Lane != lane)
                {
                    continue;
                }
                n.RollGot++;
                if (n.RollGot >= n.RollNeed)
                {
                    CompleteSpecial(n, true);
                }
                else
                {
                    Score += 20;
                }
                return;
            }

            // 2) 找最近的可判定头部
            float now = Now;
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
            HitHead(best, bestDelta);
        }

        private void HitHead(RhythmNote n, float delta)
        {
            n.Hit = true;
            judged++;
            float abs = Mathf.Abs(delta);
            if (abs <= PerfectWindow)
            {
                weightSum += 1f;
                combo++;
                Score += 300;
                Flash("PERFECT", new Color(0.55f, 1f, 0.85f));
            }
            else if (abs <= GreatWindow)
            {
                weightSum += 0.7f;
                combo++;
                Score += 200;
                Flash("GREAT", new Color(0.6f, 0.85f, 1f));
            }
            else
            {
                weightSum += 0.4f;
                combo++;
                Score += 100;
                Flash("GOOD", new Color(1f, 0.92f, 0.55f));
            }
            if (combo > maxCombo)
            {
                maxCombo = combo;
            }

            if (n.Type == 1)
            {
                n.Active = true;
                n.EndTime = n.Time + n.Param;
            }
            else if (n.Type == 2)
            {
                n.Active = true;
                n.RollNeed = Mathf.Max(2, Mathf.RoundToInt(n.Param));
                n.RollGot = 1;
                n.EndTime = n.Time + Mathf.Max(RollMinWindow, n.RollNeed * RollInterval);
            }
        }

        private void CompleteSpecial(RhythmNote n, bool success)
        {
            n.Active = false;
            if (success)
            {
                if (n.Type == 1)
                {
                    Score += 500 + Mathf.Min(combo, 100) * 3;
                    Flash("HOLD OK", new Color(0.6f, 1f, 0.75f));
                }
                else
                {
                    Score += 800 + Mathf.Min(combo, 100) * 4;
                    Flash("ROLL OK", new Color(1f, 0.85f, 0.5f));
                }
            }
            else
            {
                // judged 在 HitHead 时已经计过一次，这里不能重复计，否则准确率被拉低
                combo = 0;
                Score = Mathf.Max(0, Score - 50);
                Flash(n.Type == 1 ? "HOLD BREAK" : "ROLL FAIL", new Color(1f, 0.45f, 0.45f));
            }
        }

        public override void KeyUp(KeyCode key)
        {
            held.Remove(key);
            int lane = LaneOfKey(key);
            if (lane < 0)
            {
                return;
            }
            float now = Now;
            for (int i = 0; i < notes.Count; i++)
            {
                RhythmNote n = notes[i];
                if (n.Type != 1 || !n.Active || n.Lane != lane)
                {
                    continue;
                }
                // 提前松手：尾判失败（留 60ms 容差）
                if (now < n.EndTime - 0.06f)
                {
                    CompleteSpecial(n, false);
                }
            }
        }

        private void Flash(string text, Color color)
        {
            flashText = text;
            lastFlash = 1f;
            lastFlashTime = Time.realtimeSinceStartup;
        }

        private void PruneHeld()
        {
            for (int lane = 0; lane < 4; lane++)
            {
                KeyCode k = KeyOfLane(lane);
                if (held.Contains(k) && !Input.GetKey(k))
                {
                    held.Remove(k);
                }
            }
        }

        public override void Update(float dt, Rect area)
        {
            PruneHeld();
            if (GameOver || chart == null)
            {
                return;
            }
            if (audio == null)
            {
                // 音频对象被销毁（例如换图/切场景）→ 结算，别让窗口卡死
                loadError = "音频对象已销毁";
                Finish();
                return;
            }
            songTime = audio.time;
            float now = Now;

            for (int i = 0; i < notes.Count; i++)
            {
                RhythmNote n = notes[i];

                // 未击中的音符过判定线 → MISS
                if (!n.Hit && now - n.Time > MissWindow)
                {
                    n.Hit = true;
                    n.Grade = 4;
                    judged++;
                    combo = 0;
                    Flash("MISS", new Color(1f, 0.45f, 0.45f));
                    continue;
                }

                if (!n.Active)
                {
                    continue;
                }

                // 长音符：到尾巴 → 成功；中途松手 → 失败
                if (n.Type == 1)
                {
                    if (now >= n.EndTime)
                    {
                        CompleteSpecial(n, true);
                    }
                    else if (!held.Contains(KeyOfLane(n.Lane)))
                    {
                        CompleteSpecial(n, false);
                    }
                }
                // 连击音符：超过截止时间还没打够 → 失败
                else if (n.Type == 2)
                {
                    if (now > n.EndTime)
                    {
                        CompleteSpecial(n, n.RollGot >= n.RollNeed);
                    }
                }
            }

            if (songTime >= chartDuration - 0.05f
                || (!audio.isPlaying && songTime > 0.5f))
            {
                Finish();
            }

            if (lastFlash > 0f)
            {
                lastFlash -= dt;
            }
        }

        private void Finish()
        {
            GameOver = true;
            StopAudio();
        }

        public override void Draw(Rect area)
        {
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
            // 判定线：轨道判定块 → 外发光 → 主线 → 高光核心
            for (int lane = 0; lane < 4; lane++)
            {
                Color lc = LaneColor(lane);
                lc.a = 0.30f;
                Fill(new Rect(area.x + lane * laneW + laneW * 0.06f, hitY - 10f,
                    laneW * 0.88f, 20f), lc);
            }
            Fill(new Rect(area.x, hitY - 20f, area.width, 40f), new Color(0.30f, 0.76f, 1f, 0.10f));
            Fill(new Rect(area.x, hitY - 11f, area.width, 22f), new Color(0.36f, 0.82f, 1f, 0.26f));
            Fill(new Rect(area.x, hitY - 4f, area.width, 8f), new Color(0.55f, 0.90f, 1f));
            Fill(new Rect(area.x, hitY - 1.5f, area.width, 3f), new Color(0.95f, 1f, 1f));

            if (chart == null || (GameOver && notes.Count == 0))
            {
                Text.Anchor = TextAnchor.MiddleCenter;
                string tip = "Binguin_Arcade_Rhythm_Missing".Translate().ToString();
                if (!loadError.NullOrEmpty())
                {
                    tip += "\n" + loadError;
                }
                Widgets.Label(area, tip);
                Text.Anchor = TextAnchor.UpperLeft;
                return;
            }

            float speed = Settings == null ? 1f : Mathf.Clamp(Settings.rhythmSpeed, 0.6f, 2.4f);
            float approach = ApproachSeconds / speed;
            float notePx = (hitY - area.y) / approach;
            float now = Now;

            for (int i = 0; i < notes.Count; i++)
            {
                RhythmNote n = notes[i];
                if (n.Hit && !n.Active)
                {
                    continue;
                }
                float d = (n.Time - Offset) - songTime;
                if (d > approach)
                {
                    continue;
                }
                if (n.Type == 1 && n.Hit && n.Active)
                {
                    // 长音符按住中：画剩余尾巴
                    float tailD = (n.EndTime - Offset) - songTime;
                    float yHead = hitY - Mathf.Max(d, 0f) * notePx;
                    float yTail = hitY - Mathf.Max(tailD, 0f) * notePx;
                    DrawHoldBar(area, laneW, n.Lane, yTail, yHead, LaneColor(n.Lane), true);
                    continue;
                }
                if (d < -0.25f && !n.Active)
                {
                    continue;
                }
                if (n.Type == 1)
                {
                    float tailD = d + n.Param;
                    float yHead = hitY - d * notePx;
                    float yTail = hitY - tailD * notePx;
                    DrawHoldBar(area, laneW, n.Lane, yTail, yHead, LaneColor(n.Lane), false);
                    continue;
                }
                if (n.Type == 2)
                {
                    float y = hitY - d * notePx;
                    float h = Mathf.Max(10f, area.height * 0.03f);
                    Rect r = new Rect(area.x + n.Lane * laneW + laneW * 0.14f, y - h / 2f,
                        laneW * 0.72f, h);
                    Fill(r, LaneColor(n.Lane));
                    if (n.Active)
                    {
                        Text.Font = GameFont.Tiny;
                        Text.Anchor = TextAnchor.MiddleCenter;
                        GUI.color = Color.black;
                        Widgets.Label(r, (n.RollNeed - n.RollGot).ToString());
                        GUI.color = Color.white;
                        Text.Anchor = TextAnchor.UpperLeft;
                        Text.Font = GameFont.Small;
                    }
                    continue;
                }
                // 普通音符
                float yNorm = hitY - d * notePx;
                float hn = Mathf.Max(8f, area.height * 0.022f);
                Fill(new Rect(area.x + n.Lane * laneW + laneW * 0.12f, yNorm - hn / 2f,
                    laneW * 0.76f, hn), LaneColor(n.Lane));
            }

            // 轨道按键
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

            // 判定提示
            if (!flashText.NullOrEmpty() && lastFlash > 0f)
            {
                Text.Font = GameFont.Medium;
                Text.Anchor = TextAnchor.MiddleCenter;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(lastFlash / 0.45f));
                Widgets.Label(new Rect(area.x, hitY - 96f, area.width, 30f), flashText);
                GUI.color = Color.white;
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Small;
            }

            // HUD
            float acc = judged == 0 ? 100f : Mathf.Clamp01(weightSum / judged) * 100f;
            GUI.color = new Color(0.9f, 0.95f, 1f);
            Widgets.Label(new Rect(area.x + 8f, area.y + 4f, area.width - 16f, 20f),
                "Binguin_Arcade_Rhythm_Hud".Translate(Score.ToString(), combo.ToString(), acc.ToString("0.0")));

            // 音频状态（省得看不出到底有没有声音）
            string audioState = audio == null || audio.clip == null
                ? "音频未加载"
                : ("音频 " + audio.clip.length.ToString("0.0") + "s  " + (audio.isPlaying ? "播放中" : "已停止"));
            GUI.color = new Color(0.6f, 0.7f, 0.82f);
            Widgets.Label(new Rect(area.x + 8f, area.y + 44f, area.width - 16f, 18f), audioState);
            GUI.color = Color.white;

            float prog = chartDuration <= 0f ? 0f : Mathf.Clamp01(songTime / chartDuration);
            Fill(new Rect(area.x, area.y + 64f, area.width, 3f), new Color(0.15f, 0.2f, 0.26f));
            Fill(new Rect(area.x, area.y + 64f, area.width * prog, 3f), new Color(0.4f, 0.85f, 1f));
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

        private static void DrawHoldBar(Rect area, float laneW, int lane, float yTail, float yHead,
            Color color, bool active)
        {
            float x = area.x + lane * laneW + laneW * 0.24f;
            float w = laneW * 0.52f;
            if (yHead < yTail)
            {
                float tmp = yHead;
                yHead = yTail;
                yTail = tmp;
            }
            yTail = Mathf.Max(yTail, area.y);
            yHead = Mathf.Min(yHead, area.y + area.height);
            if (yHead - yTail < 1f)
            {
                return;
            }
            Color c = color;
            c.a = active ? 0.9f : 0.55f;
            Fill(new Rect(x, yTail, w, yHead - yTail), c);
            Fill(new Rect(x - 2f, yTail - 3f, w + 4f, 6f), color);
            Fill(new Rect(x - 2f, yHead - 3f, w + 4f, 6f), color);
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
