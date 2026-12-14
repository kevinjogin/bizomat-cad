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
        public const string PlatformUrl = "https://bizomat.ai/";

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

        public const float WordmarkWidth = 1264.7f, Height = 246f, BWidth = 203f;
        // On the mark the B's cap height (240 units from y = 3) is half the tile (shared/brand/construct.py).
        public const float CapTop = 3f, Cap = 240f, MarkBHeight = 0.5f;
        public const string WordmarkPath = "M0 243L0 3L49.5 3L49.5 100.7L75 100.7L147.9 3L202 3L114.8 117.8L203 243L146.2 243L75 141.1L49.5 141.1L49.5 243ZM254 243L254 3L417.9 3L417.9 43.5L303.5 43.5L303.5 101.7L401.5 101.7L401.5 142.2L303.5 142.2L303.5 202.5L417.9 202.5L417.9 243ZM537.2 243L460.5 3L511.4 3L570 190.3L571.7 190.3L629.7 3L679.5 3L602.8 243ZM827.6 245.8L814.6 245.6L803.8 245.2L793.8 244.4L783.8 243.2L775.7 241.8L768.4 240.1L761.7 237.9L756.4 235.6L751.6 232.9L746.9 229.6L742.8 225.7L739.3 221.4L736.2 216.5L733.6 211.2L731.6 205.3L729.7 198.1L727.6 186.4L726.2 172.4L725.2 149.2L724.9 123L725.2 96.8L726.2 73.6L727.6 59.6L729.7 47.9L732.4 38.3L735.4 31L739.3 24.6L741.7 21.5L744 19.1L746.9 16.4L749.6 14.4L756.4 10.4L764.3 7.2L773.5 4.6L784.7 2.6L798.7 1.2L814.6 0.4L832.4 0.2L848 0.8L862.7 2L874.7 3.7L885.1 6.1L892.9 8.9L899.7 12.2L905.4 16.1L908.4 18.7L910.7 21.1L914.9 26.5L918.3 32.6L921.2 40.1L923.5 48.6L925.1 56.5L926.2 65.2L926.9 73.6L927.6 86.7L928.1 102.2L928.3 119.4L928.2 138.3L927.8 154.3L926.7 175.8L925.1 189.5L923.8 196L922.2 202.8L920.2 208.9L918 213.9L915.5 218.5L912.9 222.3L910 225.7L906.7 228.8L902.7 231.9L898.6 234.4L894.1 236.6L889.1 238.6L883.7 240.3L877.8 241.7L871.5 242.9L863.7 243.9L846.9 245.3ZM825.8 205.3L840.3 205.1L851.7 204.2L858.3 203L863.7 201L866.3 199.6L868.3 198L870.3 195.8L871.9 193.5L873.2 190.9L874.4 187.9L876.2 180.3L877.3 172.8L878 163.4L878.5 148.4L878.7 129L878.6 106.8L878.2 88.6L877.6 77.1L876.6 68.1L875.4 61.8L874 57.1L872.2 53L869.9 49.7L867.2 47.1L863.7 45L859.6 43.4L854.8 42.2L848.8 41.5L840.3 40.9L819.8 40.7L810.7 41L803 41.6L798 42.3L793.9 43.3L790.2 44.6L787.1 46.3L784.6 48.2L782.7 50.4L780.8 53.3L779.3 56.7L778 60.7L776.9 65.7L775.5 76.5L774.8 91.5L774.4 116.1L774.6 144.3L775.1 161.5L775.7 171.7L777.1 181.2L778.9 188.3L781.1 193.3L784 197.2L787.3 199.9L792 202.1L797.3 203.6L803.4 204.4L813.8 205.1ZM1080.3 245.8L1060.3 245.4L1037.5 244.4L1015.4 242.8L992.8 240.6L992.8 201.1L1032.3 204.1L1046.8 204.9L1060.3 205.3L1072.8 205.3L1083.2 204.8L1091.6 204L1098.2 202.8L1103.6 201.2L1107.5 199.3L1110.4 196.9L1112.6 194L1113.9 190.7L1114.7 186.4L1115.1 179.9L1115.2 172L1114.6 162.6L1114 159.1L1113.1 156.2L1112 153.7L1110.6 151.9L1108.9 150.4L1106.6 149.2L1102.5 147.9L1097.2 146.9L1038.8 139.7L1032.4 138.7L1027 137.6L1019 135.2L1011.7 132L1005.4 128L1000.4 123.6L997.8 120.6L995.6 117.4L993.5 113.9L991.6 109.8L990 105.4L988.8 101.3L987 91.2L986.3 84.7L985.9 77.7L985.8 70L986 63.4L986.5 57.2L987.2 51.3L988.2 45.9L989.5 40.9L992.2 33.9L995.8 27.3L997.8 24.3L1000.4 21.1L1005.4 16.1L1011.1 12.1L1017.9 8.5L1025.4 5.6L1033.5 3.5L1044.4 1.9L1058.1 0.7L1071.9 0.2L1088.1 0.4L1106.8 1.3L1126.9 2.9L1141.3 4.6L1152.9 6.8L1152.9 45.2L1143.9 44L1133.2 42.8L1109.6 41.2L1084.2 40.7L1073.5 40.8L1064.6 41.3L1058.5 41.9L1053.3 42.8L1048.9 43.9L1045.2 45.3L1042.4 47L1039.9 49.2L1038.3 51.5L1037.2 54.1L1036.2 59L1035.8 65.2L1035.8 73.1L1036.2 79.7L1036.9 84.1L1037.8 86.9L1039.3 89.2L1041.3 91L1043.3 92.1L1046.2 93.1L1054.1 94.9L1118.6 102.7L1128.1 104.5L1136.1 107L1140.8 109.2L1145.3 112L1148.9 114.8L1152.1 118.3L1155.3 123.1L1158.3 128.9L1160.1 133.4L1161.5 138.7L1163.5 150.4L1164.6 162.5L1164.7 176.4L1163.8 189.4L1162.1 200L1159.5 209.2L1156.2 217.1L1153.9 221L1151.8 224.1L1149.4 227L1146.6 229.8L1143.8 232.2L1140.5 234.5L1137.4 236.4L1133.6 238.2L1125.5 241.2L1117.3 243.2L1108.4 244.5L1095.1 245.5ZM1233.9 80L1226.3 79.9L1220 79.4L1215.1 78.6L1211.3 77.4L1208.2 75.7L1205.8 73.6L1204 70.8L1202.7 67.1L1202 63.6L1201.5 59.5L1201.1 45.9L1201.3 27.5L1201.6 22.2L1202.2 18L1203.8 12.7L1204.9 10.7L1206.1 9L1207.6 7.7L1209.5 6.4L1211.8 5.4L1214.4 4.6L1217.7 3.9L1222 3.4L1232 3L1242.8 3.3L1250.6 4.4L1255.4 6L1257.3 7.1L1258.9 8.3L1260.3 9.8L1261.4 11.6L1263 15.9L1263.9 20.6L1264.4 26.6L1264.7 37.1L1264.6 49.9L1264.3 58.1L1263.9 62.6L1263.1 66.9L1261.9 70.4L1260.5 72.9L1258.7 74.9L1256.4 76.5L1253.4 77.8L1249.9 78.7L1245.7 79.4L1240.3 79.8ZM1231.8 74L1245 73.6L1248.2 73.2L1250.7 72.6L1252.9 71.5L1254.7 70L1256.1 67.9L1257.1 65.3L1258 59.4L1258.4 50.1L1258.4 32L1257.8 21.6L1256.9 17.1L1255.3 13.8L1254.3 12.6L1252.9 11.6L1249.7 10.2L1244.8 9.4L1235.8 9L1225 9.2L1217.9 9.8L1214.3 10.8L1211.8 12.3L1209.9 14.5L1208.6 17.7L1207.8 21.4L1207.4 26L1207.2 48.1L1207.7 60.3L1208.3 64.1L1209.2 67.1L1210.3 69.1L1211.7 70.7L1213.4 71.9L1215.6 72.7L1220.7 73.6ZM1226.1 47.2L1226.1 61.8L1217.5 61.8L1217.5 21.4L1239.1 21.5L1243.2 22.3L1244.7 22.9L1246 23.8L1247.7 25.9L1248.5 28.4L1249 32.8L1248.9 37.3L1248.1 41L1247.3 42.9L1245.6 44.6L1243.3 45.9L1249.8 61.8L1240.5 61.8L1235 47.2ZM1226.1 28.6L1226.1 40.2L1236.1 40L1238.2 39.5L1239.6 38.4L1240.2 36.4L1240.3 33L1239.9 30.7L1239 29.6L1237.6 29L1235.6 28.7Z";
        public const string BPath = "M0 243L0 3L49.5 3L49.5 100.7L75 100.7L147.9 3L202 3L114.8 117.8L203 243L146.2 243L75 141.1L49.5 141.1L49.5 243Z";
        // The accent: the forward arrow in the B's lower counter (the name is kept from the earlier connector bar).
        public const string BarPath = "M0 243L0 3L32 3L32 243Z";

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
