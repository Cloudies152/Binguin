// ============================================================================
// 冰鹅族【低心情黑红竖线】v3 —— 三层滚动（2026-11-29）
//
// 用户需求：
//   · 心情低的冰鹅族小人周身出现红黑细竖线
//   · 从脚下升起、到头顶消失，循环播放
//   · 要动态、要省性能
//
// 方案（千问建议）：一张可垂直无缝滚动的贴图 + 竖直 quad + UV 滚动。
//   每个小人 3 层，速度/透明度/尺寸不同 ⇒ 视差感，共 3 次 draw call。
//   时间用 TicksGame（暂停冻结、快进加速），零每帧分配。
// ============================================================================

using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

using Binguin.Helper;

namespace Binguin.Feature.Appearance
{
    [StaticConstructorOnStartup]
    public static class Patch_BinguinMoodAura
    {
        private const float MoodThreshold = 0.3f;
        private const int LayerCount = 3;

        /// <summary>每 tick 的 UV 位移（约 1 圈 / 3 秒）；三层速度不同。</summary>
        private static readonly float[] LayerSpeed = { 0.0030f, 0.0048f, 0.0075f };
        private static readonly float[] LayerAlpha = { 0.42f, 0.68f, 1.00f };
        private static readonly float[] LayerWidth = { 2.6f, 2.3f, 2.0f };
        private static readonly float[] LayerHeight = { 2.9f, 2.6f, 2.3f };
        private static readonly float[] LayerYOffset = { 0.0f, 0.05f, 0.10f };

        private static Material[] layerMats;

        // ★ 性能：本 Postfix 每个被渲染的小人每帧都会调用，异常时不能每帧刷日志
        private static int lastErrorLogTick = -100000;

        static Patch_BinguinMoodAura()
        {
            try
            {
                Harmony harmony = new Harmony("binguin.race.moodaura");
                MethodInfo target = AccessTools.Method(typeof(PawnRenderer), "RenderPawnAt",
                    new Type[] { typeof(Vector3), typeof(Rot4?), typeof(bool) });
                if (target == null)
                {
                    target = AccessTools.Method(typeof(PawnRenderer), "RenderPawnAt");
                }
                if (target != null)
                {
                    harmony.Patch(target, null, new HarmonyMethod(
                        typeof(Patch_BinguinMoodAura).GetMethod("Postfix",
                            BindingFlags.Static | BindingFlags.NonPublic)));
                    BinguinLogUtility.Log("低心情滚动竖线补丁已挂载。", isDebug: false);
                }
                else
                {
                    BinguinLogUtility.Log("未找到 PawnRenderer.RenderPawnAt，低心情竖线不会显示。",
                        severity: 1, isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("低心情竖线补丁挂载失败：" + e, severity: 2, isDebug: false);
            }
        }

        private static void EnsureMaterials()
        {
            if (layerMats != null)
            {
                return;
            }
            Material src = MaterialPool.MatFrom("Effects/BinguinMoodBars",
                ShaderDatabase.Transparent, Color.white);
            if (src == null)
            {
                layerMats = new Material[0];
                return;
            }
            layerMats = new Material[LayerCount];
            for (int i = 0; i < LayerCount; i++)
            {
                Material m = new Material(src);
                if (m.mainTexture != null)
                {
                    // 自己的贴图，设为 Repeat 才能无缝滚动
                    m.mainTexture.wrapMode = TextureWrapMode.Repeat;
                }
                layerMats[i] = m;
            }
        }

        private static void Postfix(Pawn ___pawn, Vector3 drawLoc)
        {
            try
            {
                Pawn pawn = ___pawn;
                if (pawn == null || !pawn.Spawned || pawn.Dead || pawn.Destroyed)
                {
                    return;
                }
                if (!BinguinRaceUtility.IsBinguin(pawn) || !pawn.RaceProps.Humanlike)
                {
                    return;
                }
                // ★ 用户要求：征召 / 被选中时不画特效，避免遮挡操作
                if (pawn.Drafted)
                {
                    return;
                }
                if (Find.Selector != null && Find.Selector.IsSelected(pawn))
                {
                    return;
                }
                if (pawn.needs == null || pawn.needs.mood == null)
                {
                    return;
                }
                float mood = pawn.needs.mood.CurLevel;
                if (mood >= MoodThreshold)
                {
                    return;
                }
                Camera cam = Find.Camera;
                if (cam == null || Find.TickManager == null)
                {
                    return;
                }

                EnsureMaterials();
                if (layerMats.Length == 0)
                {
                    return;
                }

                float severity = Mathf.Clamp01((MoodThreshold - mood) / MoodThreshold);
                int ticks = Find.TickManager.TicksGame;
                float yaw = cam.transform.rotation.eulerAngles.y;
                float flicker = 0.9f + 0.1f * Mathf.Sin(ticks * 0.03f + pawn.thingIDNumber);

                for (int i = 0; i < layerMats.Length; i++)
                {
                    Material mat = layerMats[i];
                    float offset = (ticks * LayerSpeed[i] + i * 0.37f) % 1f;
                    mat.mainTextureOffset = new Vector2(0f, offset);
                    float alpha = Mathf.Clamp01((0.30f + 0.55f * severity) * LayerAlpha[i] * flicker);
                    mat.color = new Color(1f, 1f, 1f, alpha);

                    Vector3 center = drawLoc + new Vector3(0f, 1.20f + LayerYOffset[i], 0f);
                    Matrix4x4 matrix = Matrix4x4.TRS(center, Quaternion.Euler(0f, yaw, 0f),
                        new Vector3(LayerWidth[i], LayerHeight[i], 1f));
                    UnityEngine.Graphics.DrawMesh(MeshPool.plane10, matrix, mat, 0);
                }
            }
            catch (Exception e)
            {
                int now = GenTicks.TicksGame;
                if (now - lastErrorLogTick >= 600)
                {
                    lastErrorLogTick = now;
                    BinguinLogUtility.Log("低心情竖线绘制异常：" + e.Message, severity: 1, isDebug: false);
                }
            }
        }
    }
}
