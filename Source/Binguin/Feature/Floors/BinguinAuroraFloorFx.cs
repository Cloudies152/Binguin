// ============================================================================
// 极光地板动态效果（2026-12-26 第二版，自己实现，不用涅瓦莲代码）
//
// ★ 第一版失败原因：把整张图逐行扭曲，瓷砖网格线出现 S 形弯曲，画面很丑。
//   这一版改成 **只移动色度层**：
//     · 把原极光贴图拆成亮度 Y + 色度 Cb/Cr；
//     · 每一帧只把 Cb/Cr 按行轻微横移、做循环流动；
//     · 亮度 Y / 白线 / 瓷砖网格完全不跟着动，所以网格线永远是直的；
//     · 再对有色区域做很轻的呼吸亮度，增加“极光”感。
//   12 张 256×256 循环帧，GameComponent 每 15 tick 换一帧，约 3 秒一轮。
// ============================================================================

using System;
using RimWorld;
using UnityEngine;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Floors
{
    public class GameComponent_BinguinAuroraFloorFx : GameComponent
    {
        private const int FrameCount = 12;
        private const int TicksPerFrame = 15; // 12 帧 × 15 tick，一轮约 3 秒
        private const string FramePathPrefix = "Things/Floor/Binguin/AuroraVeilFrames/AuroraVeilFrame";

        private static Texture2D[] frames;
        private static Material auroraMat;
        private int lastFrame = -1;
        private bool failed;

        public GameComponent_BinguinAuroraFloorFx(Game game) : base()
        {
        }

        public override void GameComponentTick()
        {
            if (failed || Find.TickManager == null) return;
            if (Find.TickManager.TicksGame % TicksPerFrame != 0) return;

            if (auroraMat == null)
            {
                TerrainDef def = DefDatabase<TerrainDef>.GetNamedSilentFail("Binguin_AuroraVeilFloor");
                if (def != null && def.graphic != null)
                {
                    auroraMat = def.graphic.MatSingle;
                }
                if (auroraMat == null) return;
            }
            if (frames == null && !LoadFrames()) return;

            int frame = (Find.TickManager.TicksGame / TicksPerFrame) % frames.Length;
            if (frame == lastFrame) return;
            lastFrame = frame;
            try
            {
                auroraMat.mainTexture = frames[frame];
            }
            catch (Exception e)
            {
                failed = true;
                BinguinLogUtility.Log("极光地板动态帧切换失败：" + e.Message, severity: 1, isDebug: false);
            }
        }

        private bool LoadFrames()
        {
            Texture2D[] loaded = new Texture2D[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                Texture2D tex = ContentFinder<Texture2D>.Get(FramePathPrefix + i.ToString("00"), false);
                if (tex == null)
                {
                    failed = true;
                    BinguinLogUtility.Log("极光地板动态帧缺失：" + FramePathPrefix + i.ToString("00"), severity: 1, isDebug: false);
                    return false;
                }
                loaded[i] = tex;
            }
            frames = loaded;
            return true;
        }
    }
}
