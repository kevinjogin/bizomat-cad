using System;
using System.Collections.Generic;
using System.Linq;
using OpenSketch.Sw.Core;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace OpenSketch.Sw
{
    /// <summary>
    /// Where add_features puts its features in the tree ("position"): "auto" inserts shape features above the
    /// fillets and chamfers at the end of the tree (TreeOrder), {"before"|"after": "&lt;feature&gt;"} where the AI says,
    /// "end" (and no position, from an older server) at the end. The rollback bar is moved there, the features are
    /// made, and the bar goes back to the end; the features below are rebuilt and their state reported.
    /// </summary>
    public sealed partial class Commands
    {
        sealed class Placed
        {
            public string Where;                       // "before Fillet1"
            public List<string> Below = new List<string>(); // the features that were rolled back
        }

        Placed PlaceNewFeatures(IModelDoc2 m, Dictionary<string, object> a, List<object> feats)
        {
            a.TryGetValue("position", out var pos);
            string before = null, after = null;
            if (pos is string s)
            {
                if (s != "auto") return null;
                var tree = Tree(m).Select(f => (f.Name, f.GetTypeName2())).ToList();
                before = TreeOrder.InsertBefore(tree, feats.Select(o => J.Str(J.Obj(o), "type") ?? ""));
            }
            else if (pos is Dictionary<string, object> d)
            {
                before = J.Str(d, "before");
                after = J.Str(d, "after");
            }
            if (string.IsNullOrEmpty(before) && string.IsNullOrEmpty(after)) return null;
            var target = before ?? after;
            var tf = Feature(m, target) ?? throw new UserError($"No feature '{target}' in the tree to insert {(before != null ? "before" : "after")}.");
            var all = Tree(m);
            var at = all.FindIndex(f => f.Name == tf.Name);
            var placed = new Placed { Where = (before != null ? "before " : "after ") + tf.Name };
            if (at >= 0)
                foreach (var f in all.Skip(before != null ? at : at + 1))
                    if (!TreeOrder.Neutral.Contains(f.GetTypeName2() ?? "")) placed.Below.Add(f.Name);
            if (placed.Below.Count == 0) return null; // already the end
            var where = before != null ? swMoveRollbackBarTo_e.swMoveRollbackBarToBeforeFeature : swMoveRollbackBarTo_e.swMoveRollbackBarToAfterFeature;
            if (!m.FeatureManager.EditRollback((int)where, tf.Name))
                throw new UserError($"SOLIDWORKS would not move the rollback bar {placed.Where}.");
            // The server predicted each feature on the whole body (with the fillets below): volumes and boxes do not
            // apply up here, so the made features are checked as when there is no prediction.
            foreach (var o in feats)
            {
                var ex = J.Obj(J.Obj(o), "expect");
                if (ex == null) continue;
                ex.Remove("dv");
                ex.Remove("bbox");
                ex.Remove("tool_bbox");
            }
            return placed;
        }

        /// <summary>The rollback bar back to the end, and how the features below the new ones rebuilt.</summary>
        static void RollForward(IModelDoc2 m, Placed placed, Dictionary<string, object> res)
        {
            if (placed == null) return;
            try
            {
                m.FeatureManager.EditRollback((int)swMoveRollbackBarTo_e.swMoveRollbackBarToEnd, "");
            }
            catch (Exception ex)
            {
                Log.Write("roll forward: " + ex.Message);
            }
            m.EditRebuild3();
            if (res == null) return;
            res["inserted"] = placed.Where;
            var rows = new List<object>();
            var broken = new List<string>();
            foreach (var name in placed.Below)
            {
                var f = Feature(m, name);
                if (f == null) continue;
                var code = f.GetErrorCode2(out var warn);
                var state = code == 0 ? "ok" : warn ? "warning" : "error";
                var row = J.O("name", name, "state", state);
                if (code != 0)
                {
                    row["reason"] = ErrorText(code);
                    if (!warn) broken.Add(name);
                }
                rows.Add(row);
            }
            res["features_below"] = rows;
            if (broken.Count > 0)
                res["note"] = "The new features went in " + placed.Where + "; " + string.Join(", ", broken) +
                              " below them no longer rebuild: edit them (their edges changed) or delete and make them again.";
        }
    }
}
