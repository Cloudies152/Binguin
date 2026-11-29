// ============================================================================
// 冰鹅族【低心情黑红竖条】（2026-11-29）
//
// 用户需求：
//   · 心情低的冰鹅族小人周身出现细竖条
//   · 竖条是环绕在身体周围，不是涂在身上
//   · 越低落越浓，心情恢复后消失
//
// 实现：PawnRenderer.RenderPawnAt 后置，在冰鹅族小人位置画一张
//       「环状竖条」billboard（贴图 Effects/BinguinLowMoodBars）。
//       只画在小人周身，不遮挡脸部；按心情调透明度。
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
        /// <summary>低于这个心情开始出现。</summary>
        private const float MoodThreshold = 0.3f;
        private const float Width = 2.2f;
        private const float Height = 2.8f;

        private static readonly Material AuraMat = MaterialPool.MatFrom(
            "Effects/BinguinLowMoodBars", ShaderDatabase.Transparent);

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
                    BinguinLogUtility.Log("低心情竖条补丁已挂载。", isDebug: false);
                }
                else
                {
                    BinguinLogUtility.Log("未找到 PawnRenderer.RenderPawnAt，低心情竖条不会显示。",
                        severity: 1, isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("低心情竖条补丁挂载失败：" + e, severity: 2, isDebug: false);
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
                float flicker = 0.9f + 0.1f * Mathf.Sin(Time.realtimeSinceStartup * 2.2f + pawn.thingIDNumber);
                float alpha = (0.30f + 0.55f * severity) * flicker;

                float yaw = cam.transform.rotation.eulerAngles.y;
                float altitude = AltitudeLayer.MoteOverhead.AltitudeFor();
                Vector3 pos = drawLoc + new Vector3(0f, 1.35f + altitude, 0f);
                AuraMat.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
                Matrix4x4 matrix = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f),
                    new Vector3(Width, Height, 1f));
                UnityEngine.Graphics.DrawMesh(MeshPool.plane10, matrix, AuraMat, 0);
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("低心情竖条绘制异常：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }
}
