using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSketch.Sw.Core
{
    /// <summary>
    /// The KEVOS® names and logo for what people see in SOLIDWORKS and in the Companion. The logo is drawn from these
    /// paths (no image files to ship): the brand's own (shared/brand/glyphs.mjs, the same as opensketch/bizomat_brand.py),
    /// straight lines only, filled even-odd. Navy word, teal forward arrow (the B's lower counter). Only plain numbers
    /// here, so the Linux tests compile it; the add-in and the Companion draw it with GDI+.
    /// </summary>
    public static class BrandArt
    {
        public const string Platform = "KEVOS®";
        public const string Product = "KEVOS® CAD Automation";
        public const string ShortProduct = "CAD Automation";
        public const string Companion = "KEVOS® Companion";
        public const string Package = "KEVOS® CAD Automation for SOLIDWORKS";
        public const string PlatformUrl = "https://kevos.com/";

        /// <summary>The CommandManager tab is named after the platform. Tabs of earlier versions stay in SOLIDWORKS'
        /// settings until removed: "KEVOS" (0.11 and earlier) and "CADOS" (0.12.0 to 0.12.2).</summary>
        public const string TabName = Platform;
        public static readonly string[] OldTabNames = { "KEVOS", "CADOS", "BIZOMAT" };

        /// <summary>The tabs to remove before the tab is made again: the earlier names, then this one.</summary>
        public static string[] TabsToReplace()
        {
            var all = new string[OldTabNames.Length + 1];
            OldTabNames.CopyTo(all, 0);
            all[OldTabNames.Length] = TabName;
            return all;
        }

        public const float WordmarkWidth = 2048f, Height = 265f, BWidth = 392.2f;
        // Keep the K proportional to the shared 512-unit tile.
        public const float CapTop = 0f, Cap = 265f, MarkBHeight = 0.5796875f;
        public const string WordmarkPath = "M0 0L48 0L48 225L262 0L324 1L69 265L66 265L0 200ZM422 0L728 0L728 43L490 42L467 37L446 27L428 11ZM786 0L841 1L982 264L930 264ZM1089 0L1143 0L1138 11L1046 165L1029 181L1016 189L997 196L974 198ZM1221 0L1462 0L1514 52L1514 240L1235 240L1183 188L1183 42L1230 42L1230 198L1467 198L1467 42L1301 43L1282 41L1260 35L1242 25L1226 10ZM1592 0L1918 0L1913 9L1893 26L1873 35L1855 39L1639 40L1639 100L1866 100L1918 152L1918 240L1593 240L1597 232L1615 216L1631 208L1653 202L1671 200L1871 200L1871 140L1644 140L1592 88ZM1994 0L2012 1L2032 11L2043 25L2048 42L2046 64L2038 79L2026 90L2005 97L1984 95L1970 88L1958 75L1951 54L1953 33L1961 18L1973 7ZM1995 9L1979 14L1968 24L1961 40L1961 57L1966 70L1976 81L1989 87L2004 88L2021 82L2030 74L2038 56L2038 40L2032 25L2022 15L2010 10ZM1979 22L2009 22L2017 25L2023 31L2025 37L2024 48L2015 58L2026 75L2012 75L2003 60L1993 60L1993 75L1979 75ZM1994 33L1993 49L2005 49L2010 45L2011 39L2008 34ZM384 42L431 42L431 198L731 198L731 240L436 240L384 188ZM481 97L710 97L710 140L481 140ZM241 158L324 240L262 240L212 189Z";
        public const string BPath = "M0.2 0.2L47.5 0.2L47.5 225.2L261.6 0.2L323.6 0.4L66.8 265L0.2 198.8ZM356.7 0.2L363.8 0.2L369.9 1.3L373.2 2.5L379.3 5.9L384.7 10.9L387.9 15.5L390.2 20.5L391.8 26.4L391.9 35.2L391.6 38.3L389.6 44.6L386.2 50.7L381.8 55.7L377.6 59L371.8 61.8L363.8 63.8L356.3 63.8L351.2 62.8L343.9 59.7L340.4 57.4L335.7 52.8L332.2 47.9L329.5 41.5L328.4 35.6L328.4 28.3L329.3 23.2L332.4 15.9L335.1 11.9L340.1 6.9L345 3.6L350 1.5ZM359.2 5.9L353.7 6.7L349.6 8L346 10L341.4 13.8L338.3 17.8L336 22.6L334.9 26.8L334.5 33.3L335.1 37.9L336.8 43.3L339.9 48.4L343.1 51.9L348.3 55.3L352.7 57.1L356.5 57.8L361.5 58L366.7 57.3L370.1 56.1L374.7 53.6L379.3 49.6L382.4 45.4L384.1 41.7L385.4 36.8L385.8 30.3L385.2 25.7L383.5 20.5L381 16.1L377.2 11.9L373.4 9.2L367.8 6.9L364 6.1ZM346.4 14.4L362.7 14.4L366.1 14.7L370.3 16.1L373.6 18.4L375.1 20.3L376.4 23.4L376.8 25.5L376.6 29.7L376.1 31.8L374.7 34.3L372.6 36.4L370.3 37.7L377.8 49.4L368.4 49.4L361.9 39.3L355.8 39.3L355.8 49.4L346.4 49.4ZM356 21.4L355.8 32.4L362.8 32.4L365.1 31.6L366.7 30.3L367.6 28.1L367.6 25.7L367.1 24.1L365.9 22.8L364 21.8L361.9 21.4ZM241.4 157.4L323.6 239.7L261.9 239.7L255.6 233.4L211.8 188.4L211.8 187.8Z";
        // The accent: the forward arrow in the B's lower counter (the name is kept from the earlier connector bar).
        public const string BarPath = "";

        // RGB
        public static readonly int[] Navy = { 10, 31, 51 };        // #0a1f33, the wordmark
        public static readonly int[] Teal = { 15, 118, 110 };      // #0f766e, buttons, links
        public static readonly int[] TealHover = { 17, 94, 89 };   // #115e59
        public static readonly int[] TealMark = { 20, 184, 166 };  // #14b8a6, the forward arrow in the logo
        public static readonly int[] Ink = { 14, 23, 38 };         // #0e1726
        public static readonly int[] Ink2 = { 51, 65, 85 };        // #334155
        public static readonly int[] Muted = { 86, 101, 122 };     // #56657a
        public static readonly int[] Paper = { 247, 249, 251 };    // #f7f9fb
        public static readonly int[] Line = { 226, 232, 240 };
        public static readonly int[] Amber = { 245, 158, 11 };     // #f59e0b, the signal colour (never text)

        /// <summary>The closed polygons of a path of M, L and Z commands, each as x0, y0, x1, y1, ...</summary>
        public static List<float[]> Polygons(string d)
        {
            var polys = new List<float[]>();
            var cur = new List<float>();
            var i = 0;

            float Number()
            {
                while (i < d.Length && (d[i] == ' ' || d[i] == ',')) i++;
                var start = i;
                while (i < d.Length && (char.IsDigit(d[i]) || d[i] == '.' || d[i] == '-')) i++;
                if (start == i) throw new FormatException("a number was expected at " + start);
                return float.Parse(d.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
            }

            void Close()
            {
                if (cur.Count >= 6) polys.Add(cur.ToArray());
                cur.Clear();
            }

            while (i < d.Length)
            {
                var c = d[i];
                if (c == 'M')
                {
                    Close();
                    i++;
                    cur.Add(Number());
                    cur.Add(Number());
                }
                else if (c == 'L')
                {
                    i++;
                    cur.Add(Number());
                    cur.Add(Number());
                }
                else if (c == 'Z' || c == 'z')
                {
                    i++;
                    Close();
                }
                else if (char.IsWhiteSpace(c) || c == ',')
                {
                    i++;
                }
                else
                {
                    throw new FormatException("only M, L and Z are drawn (" + c + " at " + i + ")");
                }
            }
            Close();
            return polys;
        }
    }
}
