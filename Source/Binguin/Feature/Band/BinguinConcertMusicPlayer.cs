using System;
using Binguin.Helper;
using RimWorld;
using UnityEngine;
using Verse;

namespace Binguin.Feature.Band
{
    // 当前曲目按索引保存，读档后重播该首。播放状态只在主线程的帧更新中访问。
    public class BinguinConcertMusicPlayer : IExposable
    {
        private int songIndex;
        private SongDef playingMusic;
        private float fallbackEndsAt = -1f;

        // ★ 2026-11-29：Find.MusicManagerPlay 每帧为 null 时原来会无限重试同一首
        //   （游戏刚启动/音乐关闭等场景下歌单卡死）。累计连续 null 帧数，
        //   超过阈值就跳过当前曲目并只警告一次。
        private const int ManagerNullSkipFrames = 30;
        private int managerNullFrames;
        private const int ManagerNullWarningKey = 2804000;

        public void ExposeData()
        {
            Scribe_Values.Look(ref songIndex, "songIndex");
        }

        // 返回 true 表示整个歌单播放完毕。背景音乐依据音轨实际完成状态换曲，
        // SoundDef 后备依据真实秒数计时，均不随游戏倍速提前截断。
        public bool Update(BinguinConcertBooking playlist)
        {
            if (playlist == null || playlist.songs.NullOrEmpty()) return true;
            MusicManagerPlay manager = Find.MusicManagerPlay;
            if (manager != null) managerNullFrames = 0;
            else managerNullFrames++;
            if (playingMusic != null)
            {
                if (manager == null)
                {
                    // 管理器连续多帧拿不到：曲目已无法跟踪完成状态，跳过它。
                    if (!ManagerNullTimedOut()) return false;
                    SkipCurrentSong(playlist);
                    return songIndex >= playlist.songs.Count;
                }
                if (manager.CurrentSong == playingMusic && manager.IsPlaying) return false;
                playingMusic = null;
                songIndex++;
            }
            if (fallbackEndsAt >= 0f)
            {
                if (Time.realtimeSinceStartup < fallbackEndsAt) return false;
                fallbackEndsAt = -1f;
                songIndex++;
            }
            if (songIndex >= playlist.songs.Count) return true;

            Binguin_SongDef song = playlist.songs[songIndex];
            if (song == null) { songIndex++; return false; }
            try
            {
                SongDef music = song.musicDef.NullOrEmpty() ? null
                    : DefDatabase<SongDef>.GetNamedSilentFail(song.musicDef);
                if (music != null && music.clip != null)
                {
                    if (manager == null)
                    {
                        // 音乐管理器尚未就绪时先不消耗曲目；连续超时后跳过，避免每帧重试同一首。
                        if (!ManagerNullTimedOut()) return false;
                        SkipCurrentSong(playlist);
                        return songIndex >= playlist.songs.Count;
                    }
                    manager.ForcePlaySong(music, false); // false：尊重玩家音乐音量。
                    playingMusic = music;
                    BinguinLogUtility.Log("演唱会背景音乐：" + music.defName, isDebug: false);
                    return false;
                }

                // 只有背景音乐不可用时才走音效后备，避免同一首歌重叠播放两遍。
                SoundDef fallback = song.soundDef.NullOrEmpty() ? null
                    : DefDatabase<SoundDef>.GetNamedSilentFail(song.soundDef);
                if (fallback != null && playlist.Map != null)
                {
                    Verse.Sound.SoundStarter.PlayOneShotOnCamera(fallback, playlist.Map);
                    fallbackEndsAt = Time.realtimeSinceStartup + song.EffectiveDurationTicks / 60f;
                    BinguinLogUtility.WarningOnce("曲目 " + song.defName
                        + " 的背景音乐不可用，改用 SoundDef 后备播放。", song.shortHash + 2801000);
                    return false;
                }
                BinguinLogUtility.WarningOnce("曲目 " + song.defName
                    + " 没有可播放的音频，跳过该曲目。", song.shortHash + 2802000);
            }
            catch (Exception e)
            {
                BinguinLogUtility.WarningOnce("播放曲目 " + song.defName + " 失败：" + e,
                    song.shortHash + 2803000);
            }
            songIndex++;
            return false;
        }

        // MusicManagerPlay 是否已连续 null 到达阈值；达到时清零计数，由调用方跳过曲目。
        private bool ManagerNullTimedOut()
        {
            if (managerNullFrames < ManagerNullSkipFrames) return false;
            managerNullFrames = 0;
            return true;
        }

        // 跳过当前曲目（清掉播放标记 + songIndex++），并按 Verse 的 key 去重只警告一次。
        private void SkipCurrentSong(BinguinConcertBooking playlist)
        {
            Binguin_SongDef song = (playlist.songs != null && songIndex < playlist.songs.Count)
                ? playlist.songs[songIndex] : null;
            string label = song != null ? song.defName : ("#" + songIndex.ToString());
            playingMusic = null;
            fallbackEndsAt = -1f;
            songIndex++;
            BinguinLogUtility.WarningOnce("音乐管理器长时间不可用，跳过曲目 " + label + "。",
                ManagerNullWarningKey);
        }
    }
}
