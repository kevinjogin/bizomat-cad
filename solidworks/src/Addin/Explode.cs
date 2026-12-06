using System;
using System.Collections.Generic;
using System.Linq;
using OpenSketch.Sw.Core;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace OpenSketch.Sw
{
    /// <summary>
    /// Exploded views (op "explode"): in each configuration asked for (all by default) a new exploded view with the
    /// steps the server planned (assembly.explode_plan) or the AI gave: {components, direction [x,y,z] in assembly
    /// coordinates, distance mm}. SOLIDWORKS takes a step's direction as an axis of its explode triad (X, Y or Z) and a
    /// reverse flag, so each step is made, the component's exploded position read back, and the step made again along
    /// another axis or reversed until the part moved the way it was meant to (as features are checked against the
    /// prediction). The view is collapsed afterwards and the configuration that was active is shown again.
    /// </summary>
    public sealed partial class Commands
    {
        Dictionary<string, object> Explode(Dictionary<string, object> a)
        {
            var m = Assembly(a);
            var asm = (IAssemblyDoc)m;
            var steps = J.Arr(a, "steps") ?? throw new UserError("steps is missing.");
            if (steps.Count == 0) throw new UserError("No explode steps: the assembly needs at least two components.");
            var all = (m.GetConfigurationNames() as object[] ?? new object[0]).Cast<string>().ToList();
            var want = J.Strs(a, "configurations");
            var cfgs = want.Count > 0 ? want : all;
            foreach (var n in cfgs)
                if (!all.Contains(n)) throw new UserError($"No configuration '{n}' in {m.GetTitle()}. Configurations: {string.Join(", ", all)}.");
            var collapse = J.Bool(a, "collapse", true);
            var active = (m.GetActiveConfiguration() as IConfiguration)?.Name;
            var rows = new List<object>();
            try
            {
                foreach (var cfgName in cfgs)
                {
                    if (Bridge.CommandContext.Current?.CancelRequested == true) break;
                    rows.Add(ExplodeOne(m, asm, cfgName, steps, collapse));
                }
            }
            finally
            {
                if (active != null && (m.GetActiveConfiguration() as IConfiguration)?.Name != active) m.ShowConfiguration2(active);
                m.GraphicsRedraw2();
            }
            var failed = rows.Cast<Dictionary<string, object>>().Count(r => J.Str(r, "state") == "error");
            var res = J.O("doc", Ref(m), "title", m.GetTitle(), "configurations", rows, "active_configuration", active);
            if (failed == rows.Count) throw new UserError("No exploded view was made: " + string.Join("; ", rows.Cast<Dictionary<string, object>>().Select(r => J.Str(r, "reason"))), res);
            return res;
        }

        Dictionary<string, object> ExplodeOne(IModelDoc2 m, IAssemblyDoc asm, string cfgName, List<object> steps, bool collapse)
        {
            var row = J.O("configuration", cfgName);
            if (!m.ShowConfiguration2(cfgName))
            {
                row["state"] = "error";
                row["reason"] = $"SOLIDWORKS would not show the configuration {cfgName}";
                return row;
            }
            var before = ViewNames(asm, cfgName);
            if (!asm.CreateExplodedView())
            {
                row["state"] = "error";
                row["reason"] = "SOLIDWORKS would not make an exploded view in " + cfgName;
                return row;
            }
            var view = ViewNames(asm, cfgName).Except(before).FirstOrDefault() ?? ViewNames(asm, cfgName).LastOrDefault();
            row["view"] = view;
            var conf = (IConfiguration)m.GetActiveConfiguration();
            var made = new List<object>();
            var notes = new List<string>();
            var i = 0;
            foreach (var o in steps)
            {
                i++;
                var s = J.Obj(o) ?? throw new UserError($"step {i} must be an object.");
                Bridge.CommandContext.Progress(i - 1, steps.Count, "explode " + cfgName);
                var comps = new List<IComponent2>();
                foreach (var name in J.Strs(s, "components"))
                {
                    IComponent2 c;
                    try
                    {
                        c = Component(m, name);
                    }
                    catch (UserError)
                    {
                        notes.Add($"step {i}: no component {name} in {cfgName}");
                        continue;
                    }
                    if (c.IsSuppressed())
                    {
                        notes.Add($"step {i}: {name} is suppressed in {cfgName}");
                        continue;
                    }
                    comps.Add(c);
                }
                if (comps.Count == 0) continue;
                var dir = J.V3(s, "direction") ?? throw new UserError($"step {i}: direction [x,y,z] is missing.");
                if (dir.Length < 1e-9) throw new UserError($"step {i}: direction must not be zero.");
                dir = dir * (1 / dir.Length);
                var dist = J.Num(s, "distance");
                if (!(dist > 0)) throw new UserError($"step {i}: distance must be more than 0 mm.");
                made.Add(ExplodeStep(m, conf, comps, dir, dist, i));
            }
            row["steps"] = made;
            if (notes.Count > 0) row["notes"] = notes;
            var bad = made.Cast<Dictionary<string, object>>().Count(r => J.Str(r, "state") == "error");
            row["state"] = made.Count == 0 ? "error" : bad > 0 ? "warning" : "ok";
            if (made.Count == 0) row["reason"] = "no step could be made in " + cfgName;
            if (collapse && view != null) asm.ShowExploded2(false, view);
            return row;
        }

        static List<string> ViewNames(IAssemblyDoc asm, string cfg) =>
            (asm.GetExplodedViewNames2(cfg) as object[] ?? new object[0]).Cast<string>().ToList();

        /// <summary>One step, made along the triad axis that moves the components the way they are meant to go.</summary>
        Dictionary<string, object> ExplodeStep(IModelDoc2 m, IConfiguration conf, List<IComponent2> comps, Vec3 dir, double distMm, int index)
        {
            var row = J.O("components", comps.Select(c => (object)c.Name2).ToList(), "direction", J.Pt(dir, 6), "distance", distMm);
            var start = Origin(comps[0]);
            var want = dir * distMm;
            var axes = new[] { 0, 1, 2 }.OrderByDescending(k => Math.Abs(k == 0 ? dir.X : k == 1 ? dir.Y : dir.Z)).ToList();
            var tried = new List<string>();
            foreach (var axis in axes)
            {
                var comp = axis == 0 ? dir.X : axis == 1 ? dir.Y : dir.Z;
                foreach (var reverse in new[] { comp < 0, comp >= 0 })
                {
                    m.ClearSelection2(true);
                    var sel = comps.All(c => c.Select4(true, null, false));
                    if (!sel)
                    {
                        tried.Add("could not select the components");
                        break;
                    }
                    var step = conf.AddExplodeStep2(distMm * Units.M, axis, reverse, 0, 0, false, false, false, out var err) as IExplodeStep;
                    m.ClearSelection2(true);
                    if (step == null || err != (int)swCreateExplodeStepError_e.swCreateExplodeStepError_Successful)
                    {
                        tried.Add($"axis {"XYZ"[axis]}{(reverse ? " reversed" : "")}: {Enum.GetName(typeof(swCreateExplodeStepError_e), err) ?? err.ToString()}");
                        if (step != null) conf.DeleteExplodeStep(step.Name);
                        continue;
                    }
                    var moved = Moved(step, start, want);
                    if (moved == null)
                    {
                        row["name"] = step.Name;
                        row["state"] = "ok";
                        row["note"] = "made along the triad's " + "XYZ"[axis] + " axis; SOLIDWORKS did not report where the part went, so check the view";
                        return row;
                    }
                    var off = (moved.Value - want).Length;
                    if (off <= Math.Max(0.5, 0.02 * distMm))
                    {
                        row["name"] = step.Name;
                        row["state"] = "ok";
                        if (tried.Count > 0) row["note"] = "made after: " + string.Join("; ", tried);
                        return row;
                    }
                    tried.Add($"axis {"XYZ"[axis]}{(reverse ? " reversed" : "")} moved it {Fmt(moved.Value)} mm");
                    conf.DeleteExplodeStep(step.Name);
                }
            }
            row["state"] = "error";
            row["reason"] = $"step {index}: SOLIDWORKS would not move {comps[0].Name2} by {Fmt(want)} mm: " + string.Join("; ", tried);
            return row;
        }

        static string Fmt(Vec3 v) => $"[{v.X:0.##}, {v.Y:0.##}, {v.Z:0.##}]";

        /// <summary>The component's origin in the assembly (mm), collapsed.</summary>
        static Vec3 Origin(IComponent2 c)
        {
            var xf = c.Transform2;
            var d = xf?.ArrayData as double[];
            return d == null || d.Length < 12 ? new Vec3(0, 0, 0) : new Vec3(d[9], d[10], d[11]) * 1000;
        }

        /// <summary>How far the step moved the component (mm), from the transform SOLIDWORKS keeps for it in the step.
        /// The help does not say whether that transform is the move itself or the exploded position, so both readings
        /// are taken and the one nearer the intended move is used (a wrong axis or sign is far from it either way).
        /// Null when SOLIDWORKS says nothing.</summary>
        static Vec3? Moved(IExplodeStep step, Vec3 start, Vec3 want)
        {
            object o;
            try
            {
                o = step.GetSpecificComponentXForm(0);
            }
            catch (Exception)
            {
                return null;
            }
            var d = (o as IMathTransform)?.ArrayData as double[] ?? o as double[];
            if (d == null || d.Length < 12) return null;
            var t = new Vec3(d[9], d[10], d[11]) * 1000;
            var asPosition = t - start;
            return (asPosition - want).Length < (t - want).Length ? asPosition : t;
        }
    }
}
