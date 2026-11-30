using System;
using TMPro;
using UnityEngine;

namespace AirSketch.UI
{
    /// <summary>
    /// Neo-brutalist UI theme tokens (Blueprint §3 / §10.1).
    /// </summary>
    [CreateAssetMenu(menuName = "AirSketch/Theme Config", fileName = "ThemeConfig")]
    public sealed class ThemeConfig : ScriptableObject
    {
        [Header("Colour Tokens")]
        public Color Cream = new Color32(0xFF, 0xF6, 0xE5, 0xFF); // #FFF6E5
        public Color Ink   = new Color32(0x11, 0x11, 0x11, 0xFF); // #111111
        public Color Blue  = new Color32(0x3B, 0x6C, 0xFF, 0xFF); // #3B6CFF
        public Color Green = new Color32(0x2E, 0xD4, 0x7A, 0xFF); // #2ED47A
        public Color Amber = new Color32(0xFF, 0xB0, 0x20, 0xFF); // #FFB020
        public Color Red   = new Color32(0xFF, 0x4D, 0x4D, 0xFF); // #FF4D4D

        [Header("Neo-Brutalist Geometry")]
        public float OutlineThickness = 4f;
        public Vector2 ShadowOffset = new Vector2(6f, -6f);

        [Header("Typography")]
        public TMP_FontAsset HeadingFont;
        public TMP_FontAsset BodyFont;

        public static void ApplyFont(TMP_Text text, TMP_FontAsset font)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            if (font == null)
                throw new InvalidOperationException("A ThemeConfig font asset must be assigned to every UI text component.");

            text.font = font;
        }
    }
}
