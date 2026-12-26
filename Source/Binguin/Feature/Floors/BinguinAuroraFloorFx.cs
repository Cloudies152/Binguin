// ============================================================================
// 极光地板动态效果（2026-12-26）
//   · 用 12 张从涅瓦莲极光琉璃纹理生成的循环帧，在运行期切换极光地板的
//     TerrainDef 共享材质 mainTexture；多个格子会同步看到极光缓缓流动。
//   · 材质来自 TerrainDef.graphic.MatSingle，不改 shader、不依赖涅瓦莲 DLL。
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
