using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original's caption rule: a label wider than its box is cut and ends in ".." ("Equipm..", "Voya.. 1"), and the
    /// full text pops up while the pointer is over the control. Follows text set later by code. In the other languages,
    /// whose words are longer, the letters shrink by up to a quarter first.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FitText : MonoBehaviour
    {
        Text _text;
        string _shown, _full;
        float _width;
        int _size;
        public bool Truncated { get; private set; }
        public string Full => _full;

        /// <summary>Keeps t within width (its own rect width when 0).</summary>
        public static FitText Apply(Text t, float width = 0f)
        {
            if (t == null) return null;
            var f = t.GetComponent<FitText>() ?? t.gameObject.AddComponent<FitText>();
            f._text = t;
            f._width = width;
            f._shown = null;
            if (f._size == 0) f._size = t.fontSize;
            var host = t.transform.parent != null ? t.transform.parent.GetComponent<Graphic>() : null;
            UiTooltip.AttachIfNone(host != null ? host : (Component)t, () => f.Truncated ? f._full : null);
            f.Fit();
            return f;
        }

        /// <summary>Gives a caption that was made for a narrow box more room: its whole text is fitted anew.</summary>
        public static void Widen(Text t, float width)
        {
            if (t == null) return;
            var f = t.GetComponent<FitText>();
            // the English again, so that LocSweep translates the whole caption and still knows it at a language switch
            if (f != null && f.Truncated) t.text = Core.Loc.English(f._full);
            Apply(t, width);
        }

        void LateUpdate()
        {
            if (_text != null && _text.text != _shown) Fit();
        }

        void Fit()
        {
            if (_text == null) return;
            string s = _text.text ?? "";
            if (s == _shown) return;
            _full = s;
            Core.FreezeWatch.Note("fit caption", s);
            float w = _width > 0 ? _width : _text.rectTransform.rect.width;
            Truncated = false;
            if (_text.fontSize != _size) _text.fontSize = _size;
            // wrapped text (code may switch a label to Wrap for paragraphs) is not a caption
            if (w > 4 && s.Length > 1 && !s.Contains("\n") && _text.horizontalOverflow == HorizontalWrapMode.Overflow && _text.preferredWidth > w + 0.5f)
            {
                if (!Core.Loc.IsEnglish)
                    OpenVCO.Formats.I18n.CaptionRow.Shrink(_text.fontSize, Mathf.Max(8, Mathf.CeilToInt(_size * 0.75f)),
                        size => { _text.fontSize = size; return _text.fontSize; }, () => _text.preferredWidth <= w + 0.5f);
                string cut = s;
                while (cut.Length > 1 && _text.preferredWidth > w + 0.5f)
                {
                    cut = cut.Substring(0, cut.Length - 1).TrimEnd();
                    _text.text = cut + "..";
                    Truncated = true;
                    if (_text.preferredWidth <= w) break;
                }
            }
            _shown = _text.text;
        }
    }
}
