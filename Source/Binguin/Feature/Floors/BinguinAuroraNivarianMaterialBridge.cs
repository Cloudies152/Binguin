// ============================================================================
// 极光地板动态效果（2026-12-26 修正版）
//
// ★ 上一版用逐行扭曲的 12 张自制冷帧去模仿，画面变形、很难看，已全部删除。
//   现在改成：如果游戏同时加载了涅瓦莲（Nivarian Race，且已装 RimUnity），
//   直接调用涅瓦莲原版启动器里的 AuthoredTerrainGraphic.TryBind，把它的
//   原版 "Nivarian_AuroraVeil" 材质应用到 Binguin_AuroraVeilFloor 上。
//   贴图、材质、shader、动态流光都来自原版，因此不会变形。
//
//   未加载涅瓦莲时不做任何替换：本 mod 的 AuroraVeilFloor.png 静态贴图仍可用。
//   这里用反射调用而不引用 Nivarian_Race.rimunity / Nivarian 类型，避免把
//   涅瓦莲变成硬依赖。
// ============================================================================

using System;
using System.Reflection;
using RimWorld;
using Verse;
using UnityEngine;

using Binguin.Helper;

namespace Binguin.Feature.Floors
{
    [StaticConstructorOnStartup]
    public static class BinguinAuroraNivarianMaterialBridge
    {
        private const string TerrainDefName = "Binguin_AuroraVeilFloor";
        private const string MaterialName = "Nivarian_AuroraVeil";
        private const string BootstrapTypeName = "Nivarian.NivarianSparkleTerrainBootstrap";

        static BinguinAuroraNivarianMaterialBridge()
        {
            LongEventHandler.ExecuteWhenFinished(Apply);
        }

        private static void Apply()
        {
            try
            {
                TerrainDef def = DefDatabase<TerrainDef>.GetNamedSilentFail(TerrainDefName);
                if (def == null)
                {
                    return;
                }

                Type bootstrap = null;
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Type t = null;
                    try
                    {
                        t = assemblies[i].GetType(BootstrapTypeName, false);
                    }
                    catch (Exception)
                    {
                    }
                    if (t != null)
                    {
                        bootstrap = t;
                        break;
                    }
                }
                // 没装涅瓦莲：保持本 mod 自带的原版极光贴图（静态），不报错。
                if (bootstrap == null)
                {
                    return;
                }

                Type graphicType = bootstrap.GetNestedType("AuthoredTerrainGraphic",
                    BindingFlags.Public | BindingFlags.NonPublic);
                if (graphicType == null)
                {
                    BinguinLogUtility.Log("极光地板：没找到涅瓦莲 AuthoredTerrainGraphic，保持静态贴图。", severity: 1, isDebug: false);
                    return;
                }
                MethodInfo tryBind = graphicType.GetMethod("TryBind",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (tryBind == null)
                {
                    BinguinLogUtility.Log("极光地板：没找到涅瓦莲 AuthoredTerrainGraphic.TryBind，保持静态贴图。", severity: 1, isDebug: false);
                    return;
                }

                object result = tryBind.Invoke(null, new object[] { def, def.graphic, MaterialName });
                if (result is bool && (bool)result)
                {
                    BinguinLogUtility.Log("极光地板：已使用涅瓦莲原版极光琉璃材质（动态流光）。", isDebug: false);
                }
                else
                {
                    BinguinLogUtility.Log("极光地板：涅瓦莲原版材质绑定返回 false，保持静态贴图。", severity: 1, isDebug: false);
                }
            }
            catch (Exception e)
            {
                BinguinLogUtility.Log("极光地板：应用涅瓦莲原版材质失败，保持静态贴图：" + e.Message, severity: 1, isDebug: false);
            }
        }
    }
}
