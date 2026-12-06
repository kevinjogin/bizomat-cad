using System;
using System.Collections.Generic;
using System.Linq;

namespace OpenSketch.Sw.Core
{
    /// <summary>
    /// Where new features go in a part's tree, as a professional SOLIDWORKS user places them: the shape first
    /// (bosses, cuts, holes, patterns, shells), cosmetic edge features last (fillets and chamfers), so a later
    /// change to the shape never leaves a fillet without its edge. New shape features are therefore inserted above
    /// the fillets and chamfers at the end of the tree (the rollback bar is moved there, then back to the end).
    /// </summary>
    public static class TreeOrder
    {
        /// <summary>SOLIDWORKS feature type names (IFeature.GetTypeName2) of cosmetic edge features.</summary>
        public static readonly HashSet<string> Cosmetic = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Fillet", "VarFillet", "FaceFillet", "FullRoundFillet", "Chamfer", "FilletXpert", "FeatureFillet"
        };

        /// <summary>Tree items that neither shape the body nor are cosmetic: they do not end the cosmetic block.</summary>
        public static readonly HashSet<string> Neutral = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ProfileFeature", "3DProfileFeature", "RefPlane", "RefAxis", "RefPoint", "CoordSys", "OriginProfileFeature",
            "MaterialFolder", "HistoryFolder", "SensorFolder", "DetailCabinet", "CommentsFolder", "FavoriteFolder",
            "SelectionSetFolder", "EqnFolder", "DocsFolder", "SolidBodyFolder", "SurfaceBodyFolder", "EnvFolder",
            "InkMarkupFolder", "MarkupCommentFolder", "CosmeticWeldBeadFolder", "AmbientLight", "DirectionLight",
            "PointLight", "SpotLight", "BlockFolder", "LiveSectionFolder", "MateReferenceGroupFolder", "FtrFolder"
        };

        /// <summary>OpenSketch feature types that are cosmetic (they go at the end).</summary>
        public static bool IsCosmeticType(string openSketchType) => openSketchType == "fillet" || openSketchType == "chamfer";

        /// <summary>
        /// The feature to insert before, or null for the end of the tree. <paramref name="tree"/> is the part's
        /// tree in order (name, GetTypeName2); <paramref name="newTypes"/> the OpenSketch types about to be made.
        /// Only fillets and chamfers being added: the end. Otherwise: the first of the fillets and chamfers that come
        /// after the last feature that shapes the body (sketches and reference geometry in between do not count).
        /// </summary>
        public static string InsertBefore(IList<(string name, string type)> tree, IEnumerable<string> newTypes)
        {
            var types = newTypes.ToList();
            if (types.Count == 0 || types.All(t => IsCosmeticType(t) || t == "sketch" || t == "plane")) return null;
            if (!types.Any(t => t != "sketch" && t != "plane" && !IsCosmeticType(t))) return null;
            string first = null;
            for (var i = tree.Count - 1; i >= 0; i--)
            {
                var t = tree[i].type ?? "";
                if (Cosmetic.Contains(t)) first = tree[i].name;
                else if (Neutral.Contains(t) || t.EndsWith("Folder", StringComparison.OrdinalIgnoreCase)) continue;
                else break;
            }
            return first;
        }
    }
}
