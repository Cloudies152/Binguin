using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Arcade
{
    /// <summary>
    /// 音游选曲（第一级）：一歌一行，点进去再选难度。
    /// </summary>
    public class Dialog_BinguinRhythmSongs : Window
    {
        private readonly Building_BinguinArcadeMachine building;
        private Vector2 scroll;
        private List<RhythmSong> songsCache;
        private const float RowH = 66f;

        public Dialog_BinguinRhythmSongs(Building_BinguinArcadeMachine building)
        {
            this.building = building;
            doCloseButton = true;
            doCloseX = true;
            absorbInputAroundWindow = true;
            forcePause = false;
            closeOnClickedOutside = false;
        }

        public override Vector2 InitialSize
        {
            get { return new Vector2(640f, 560f); }
        }

        public override void DoWindowContents(Rect inRect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x, inRect.y, inRect.width, 32f), "Binguin_Arcade_SongPicker".Translate());
            Text.Font = GameFont.Small;

            GUI.color = new Color(0.78f, 0.85f, 0.95f);
            Widgets.Label(new Rect(inRect.x, inRect.y + 30f, inRect.width, 20f),
                "Binguin_Arcade_SongPickerHint".Translate());
            GUI.color = Color.white;

            if (songsCache == null)
            {
                songsCache = BinguinRhythmSongs.AllSongs();   // 每帧重建太浪费
            }
            List<RhythmSong> songs = songsCache;
            Rect outer = new Rect(inRect.x, inRect.y + 58f, inRect.width, inRect.height - 100f);
            float contentH = songs.Count * RowH;
            Rect view = new Rect(0f, 0f, outer.width - 20f, Mathf.Max(outer.height, contentH));
            Widgets.BeginScrollView(outer, ref scroll, view);

            RhythmSong picked = null;
            float y = 0f;
            for (int i = 0; i < songs.Count; i++)
            {
                RhythmSong song = songs[i];
                Rect row = new Rect(0f, y, view.width, RowH - 6f);
                Widgets.DrawBoxSolid(row, new Color(0.13f, 0.16f, 0.21f, 0.9f));

                Widgets.Label(new Rect(row.x + 8f, row.y + 6f, row.width - 140f, 22f), song.CleanTitle());
                GUI.color = new Color(0.7f, 0.78f, 0.88f);
                Widgets.Label(new Rect(row.x + 8f, row.y + 28f, row.width - 140f, 20f),
                    "Binguin_Arcade_SongInfo".Translate(
                        song.Duration.ToString("0.0"), song.Charts.Count.ToString()));
                GUI.color = new Color(0.68f, 0.88f, 1f);
                Widgets.Label(new Rect(row.x + 8f, row.y + 44f, row.width - 140f, 20f),
                    "Binguin_Arcade_SongLevels".Translate(
                        song.MinLevel.ToString(), song.MaxLevel.ToString()));
                GUI.color = Color.white;

                if (Widgets.ButtonText(new Rect(row.xMax - 116f, row.y + 16f, 100f, 30f),
                        "Binguin_Arcade_ChooseSong".Translate()))
                {
                    picked = song;
                    break;
                }
                y += RowH;
            }
            Widgets.EndScrollView();

            if (picked != null)
            {
                Find.WindowStack.Add(new Dialog_BinguinRhythmDifficulty(building, picked));
                Close(true);
                return;
            }
        }
    }
}
