// ============================================================================
// 冰鹅族【低心情黑红竖线】v2 —— 动态版（2026-11-29）
//
// 用户需求：
//   · 心情低的冰鹅族小人周身出现红黑细竖线
//   · 环绕在身体周围，不涂在身上
//   · 不停移动（动态）
//
// 实现：PawnRenderer.RenderPawnAt 后置，按心情严重度画 N 段小竖线：
//       每段有自己的轨道角度、半径、高度、长度、粗细；
//       角度随时间旋转、高度随时间上下浮动 ⇒ 看起来一直在转、在飘。
//       贴图 Textures/Effects/BinguinDash.png（白色单段，用材质染色）。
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
        private const int BaseCount = 14;
        private const int MaxExtraCount = 14;

        private static readonly Material DashRed = MaterialPool.MatFrom(
            "Effects/BinguinDash", ShaderDatabase.Transparent, new Color(0.78f, 0.10f, 0.12f, 1f));
        private static readonly Material DashDark = MaterialPool.MatFrom(
            "Effects/BinguinDash", ShaderDatabase.Transparent, new Color(0.05f, 0.05f, 0.06f, 1f));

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
                    BinguinLogUtility.Log("低心情动态竖线补丁已挂载。", isDebug: false);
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

        /// <summary>稳定的伪随机（渲染里不能用 Rand，否则会污染随机序列）。</summary>
        private static float Hash01(int a, int b)
        {
            unchecked
            {
                uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663);
                h ^= h >> 13;
                h *= 0x5bd1e995;
                h ^= h >> 15;
                return (h & 0xFFFF) / 65535f;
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
                if (pawn.def == null || pawn.def.defName != "Binguin" || !pawn.RaceProps.Humanlike)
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
                if (cam == null)
                {
                    return;
                }

                float severity = Mathf.Clamp01((MoodThreshold - mood) / MoodThreshold);
                float t = Time.realtimeSinceStartup;
                float yaw = cam.transform.rotation.eulerAngles.y;
                float alpha = Mathf.Clamp01((0.35f + 0.55f * severity)
                    * (0.88f + 0.12f * Mathf.Sin(t * 2.1f + pawn.thingIDNumber)));

                Vector3 basePos = drawLoc + new Vector3(0f, 0f,
                    AltitudeLayer.MoteOverhead.AltitudeFor());
                float camYaw = yaw;

                int count = BaseCount + (int)(MaxExtraCount * severity);
                int id = pawn.thingIDNumber;
                for (int i = 0; i < count; i++)
                {
                    float s1 = Hash01(id, i * 7 + 1);
                    float s2 = Hash01(id, i * 7 + 2);
                    float s3 = Hash01(id, i * 7 + 3);
                    float s4 = Hash01(id, i * 7 + 4);
                    float s5 = Hash01(id, i * 7 + 5);
                    float s6 = Hash01(id, i * 7 + 6);

                    // 绕小人缓慢旋转
                    float angle = i * Mathf.PI * 2f / count
                        + t * (0.18f + 0.12f * s1)
                        + s2 * 0.5f;
                    float radius = 0.62f + 0.32f * s3;

                    // 高度上下飘
                    float bob = Mathf.Sin(t * (0.9f + 0.6f * s4) + i * 1.7f) * 0.10f;
                    float y = 0.45f + 1.15f * s5 + bob;

                    float w = 0.045f + 0.045f * s6;
                    float h = 0.18f + 0.30f * Hash01(id, i * 7 + 7);

                    Vector3 pos = basePos + new Vector3(
                        Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius);

                    bool red = (i % 2 == 0);
                    Material mat = red ? DashRed : DashDark;
                    mat.color = new Color(mat.color.r, mat.color.g, mat.color.b, alpha);

                    Matrix4x4 matrix = Matrix4x4.TRS(pos, Quaternion.Euler(0f, camYaw, 0f),
                        new Vector3(w, h, 1f));
                    UnityEngine.Graphics.DrawMesh(MeshPool.plane10, matrix, mat, 0);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("低心情竖线绘制异常：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }
}
