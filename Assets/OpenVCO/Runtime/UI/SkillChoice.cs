using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenVCO.UI
{
    /// <summary>An article that asks for any one of several skills (NeedAnySkill), said so that it can be read: two skills with a stroke between
    /// them, more than two in a line of their own under a heading.</summary>
    public static class SkillChoice
    {
        static string[] Keys(string any) => ItemDemands.Skills(any);

        /// <summary>For the article's window; "" when it asks for no such thing.</summary>
        public static string Line(IDictionary<string, object> item, bool inside = false)
        {
            int sex = item.TryGetValue("NeedSex", out object cut) && cut != null && !(cut is string) ? UiText.Int(item, "NeedSex") : -1;
            var lines = ItemDemands.Lines(UiText.Str(item, "NeedAnySkill"), UiText.Int(item, "NeedAnySkillLevel"), UiText.Int(item, "NeedRank"), sex, k => Core.Loc.Tr(UiText.Skill(k)), Core.Loc.Tr, UiText.Str(item, "GoodsType"));
            return string.Concat(lines.Select(l => "\n<color=" + (inside ? "#e0c8a0" : "#c8a060") + ">" + l + "</color>"));
        }

        /// <summary>Why it cannot be worn, in a few words.</summary>
        public static string Missing(string any, int level)
            => Keys(any).Length > 2 ? string.Format(Core.Loc.Tr("needs one of its skills at level {0}"), level) : string.Format(Core.Loc.Tr("needs {0} {1}"), UiText.AnySkill(any), level);
    }
}
