using RimWorld;
using Verse;

namespace Binguin.Feature.Psionics
{
    /// <summary>
    /// 「太极技能」统一标记（2026-12-22 用户要求）。
    /// 挂在 AbilityDef 的 modExtensions 上；代码用 HasModExtension&lt;DefModExtension_BinguinTaijiSkill&gt;() 识别，
    /// 不靠 defName 字符串。以后 Ability 层做通用反射时用它来分类／防递归。
    /// XML 示例：
    ///   &lt;modExtensions&gt;
    ///     &lt;li Class="Binguin.Feature.Psionics.DefModExtension_BinguinTaijiSkill, Binguin" /&gt;
    ///   &lt;/modExtensions&gt;
    /// </summary>
    public class DefModExtension_BinguinTaijiSkill : DefModExtension
    {
        // 标记默认开启；留字段方便以后按 Def 单独关掉通用反射。
        public bool reflectable = true;
    }
}
