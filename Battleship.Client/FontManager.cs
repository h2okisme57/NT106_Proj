using System;
using System.Drawing;

namespace Battleship.Client
{
    internal class FontManager
    {
        public const string DefaultVietnameseFontFamily = "Segoe UI";

        public static Font GetFont(float size, FontStyle style = FontStyle.Regular)
        {
            float scaledSize = Math.Max(Theme.MinRetroFontSize, size * Theme.RetroFontScale);
            return GetFontRaw(scaledSize, style);
        }

        public static Font GetFontRaw(float size, FontStyle style = FontStyle.Regular)
        {
            return new Font(DefaultVietnameseFontFamily, size, style, GraphicsUnit.Point);
        }
    }
}
