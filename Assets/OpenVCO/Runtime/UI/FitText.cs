using UnityEngine;
using UnityEngine.UI;

namespace OpenVCO.UI
{
    /// <summary>
    /// The original's caption rule: a label wider than its box is cut and ends in ".." ("Equipm..", "Voya.. 1"), and the
    /// full text pops up while the pointer is over the control. Follows text set later by code.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FitText : MonoBehaviour
    {
        Text _text;
        string _shown, _full;
        float _width;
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
            var host = t.transform.parent != null ? t.transform.parent.GetComponent<Graphic>() : null;
            UiTooltip.AttachIfNone(host != null ? host : (Component)t, () => f.Truncated ? f._full : null);
            f.Fit();
            return f;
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
            float w = _width > 0 ? _width : _text.rectTransform.rect.width;
            Truncated = false;
            // wrapped text (code may switch a label to Wrap for paragraphs) is not a caption
            if (w > 4 && s.Length > 1 && !s.Contains("\n") && _text.horizontalOverflow == HorizontalWrapMode.Overflow && _text.preferredWidth > w + 0.5f)
            {
                string cut = s;
                while (cut.Length > 1)
                {
                    cut = cut.Substring(0, cut.Length - 1).TrimEnd();
                    _text.text = cut + "..";
                    if (_text.preferredWidth <= w) break;
                }
                Truncated = true;
            }
            _shown = _text.text;
        }
    }
}
