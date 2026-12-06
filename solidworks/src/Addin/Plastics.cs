using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using ComTypes = System.Runtime.InteropServices.ComTypes;
using Microsoft.Win32;
using OpenSketch.Sw.Core;
using SolidWorks.Interop.sldworks;

namespace OpenSketch.Sw
{
    /// <summary>
    /// SOLIDWORKS Plastics (op "plastics"). The Plastics API ships with the Plastics add-in on the user's PC, not with
    /// the SOLIDWORKS API this add-in is built against, so it is found at run time:
    ///  probe: the Plastics add-in among SOLIDWORKS' registered add-ins (title, CLSID, DLL, loaded or not), the
    ///         interfaces and methods its API object exposes (from its COM type library), and the Plastics API interop
    ///         assemblies in the install folder with their public types. Nothing is changed.
    ///  load:  loads the Plastics add-in into this SOLIDWORKS session (as Tools > Add-Ins would).
    /// The simulation commands (study, material, gate, mesh, run, results) are built on what probe reports.
    /// </summary>
    public sealed partial class Commands
    {
        const int PlasticsMaxMembers = 1500;

        Dictionary<string, object> Plastics(Dictionary<string, object> a)
        {
            var action = J.Str(a, "action", "probe");
            var found = FindPlasticsAddins();
            switch (action)
            {
                case "probe":
                    return PlasticsProbe(found);
                case "load":
                    if (found.Count == 0) throw new UserError("SOLIDWORKS Plastics is not registered on this computer (no add-in titled Plastics).");
                    var add = found[0];
                    var dll = J.Str(add, "path");
                    if (string.IsNullOrEmpty(dll)) throw new UserError("SOLIDWORKS Plastics is registered without a DLL path; load it from Tools > Add-Ins.");
                    var r = app.LoadAddIn(dll);
                    // 0 loaded, 2 already loaded (ISldWorks.LoadAddIn); anything else failed
                    if (r != 0 && r != 2) throw new UserError($"SOLIDWORKS did not load Plastics ({dll}): code {r}. Load it from Tools > Add-Ins.");
                    return PlasticsProbe(FindPlasticsAddins());
                default:
                    throw new UserError($"Unknown Plastics action '{action}'. This add-in knows: probe, load.");
            }
        }

        Dictionary<string, object> PlasticsProbe(List<Dictionary<string, object>> found)
        {
            var res = J.O("registered", found.Count > 0, "addins", found);
            var sw = app.GetExecutablePath();
            res["solidworks_folder"] = sw;
            var api = new List<object>();
            foreach (var add in found)
            {
                var clsid = J.Str(add, "clsid");
                object obj = null;
                try
                {
                    obj = app.GetAddInObject(clsid);
                }
                catch (Exception ex)
                {
                    add["object_error"] = ex.Message;
                }
                add["loaded"] = obj != null;
                if (obj == null) continue;
                add["object_type"] = ComTypeName(obj);
                api.AddRange(TypeLibraryOf(obj));
            }
            res["api_from_addin_object"] = api;
            res["interop_assemblies"] = PlasticsInterops(sw, found);
            if (found.Count == 0)
                res["note"] = "SOLIDWORKS Plastics is not registered here: it is installed with SOLIDWORKS Premium or the Plastics licence (SOLIDWORKS Installation Manager).";
            else if (!found.Any(f => J.Bool(f, "loaded")))
                res["note"] = "SOLIDWORKS Plastics is installed but not loaded in this session: action \"load\" loads it (or Tools > Add-Ins).";
            return res;
        }

        /// <summary>SOLIDWORKS add-ins whose title or description says Plastics (HKLM\SOFTWARE\SolidWorks\AddIns).</summary>
        static List<Dictionary<string, object>> FindPlasticsAddins()
        {
            var o = new List<Dictionary<string, object>>();
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var adds = hk.OpenSubKey(@"SOFTWARE\SolidWorks\AddIns"))
                    {
                        if (adds == null) continue;
                        foreach (var clsid in adds.GetSubKeyNames())
                        {
                            using (var k = adds.OpenSubKey(clsid))
                            {
                                var title = k?.GetValue("Title") as string ?? "";
                                var desc = k?.GetValue("Description") as string ?? "";
                                if (title.IndexOf("Plastics", StringComparison.OrdinalIgnoreCase) < 0 &&
                                    desc.IndexOf("Plastics", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                if (o.Any(x => string.Equals(J.Str(x, "clsid"), clsid, StringComparison.OrdinalIgnoreCase))) continue;
                                o.Add(J.O("clsid", clsid, "title", title, "description", desc, "path", ComServerPath(clsid),
                                          "starts_with_solidworks", StartsWithSolidWorks(clsid)));
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("plastics registry: " + ex.Message);
                }
            }
            return o;
        }

        static string ComServerPath(string clsid)
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var hk = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot, view))
                    using (var k = hk.OpenSubKey($@"CLSID\{clsid}\InprocServer32"))
                    {
                        var p = k?.GetValue("CodeBase") as string ?? k?.GetValue("") as string;
                        if (!string.IsNullOrEmpty(p)) return p.StartsWith("file:///", StringComparison.OrdinalIgnoreCase) ? new Uri(p).LocalPath : p;
                    }
                }
                catch (Exception)
                {
                }
            }
            return null;
        }

        static bool StartsWithSolidWorks(string clsid)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey($@"Software\SolidWorks\AddInsStartup\{clsid}"))
                    return k?.GetValue("") is int v && v != 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        static string ComTypeName(object o)
        {
            try
            {
                if (o is IDispatchInfo d && d.GetTypeInfoCount(out var n) == 0 && n > 0 && d.GetTypeInfo(0, 0, out var ti) == 0)
                {
                    ti.GetDocumentation(-1, out var name, out _, out _, out _);
                    return name;
                }
            }
            catch (Exception)
            {
            }
            return o.GetType().FullName;
        }

        /// <summary>Every interface in the type library behind a COM object: its methods and properties with their
        /// parameter names (capped), which is what the Plastics API is.</summary>
        static List<object> TypeLibraryOf(object o)
        {
            var outList = new List<object>();
            if (!(o is IDispatchInfo d)) return outList;
            try
            {
                if (d.GetTypeInfoCount(out var n) != 0 || n == 0 || d.GetTypeInfo(0, 0, out var ti) != 0) return outList;
                ti.GetContainingTypeLib(out var lib, out _);
                lib.GetDocumentation(-1, out var libName, out var libDoc, out _, out _);
                outList.Add(J.O("type_library", libName, "doc", libDoc, "types", lib.GetTypeInfoCount()));
                var members = 0;
                for (var i = 0; i < lib.GetTypeInfoCount() && members < PlasticsMaxMembers; i++)
                {
                    lib.GetTypeInfo(i, out var t);
                    lib.GetDocumentation(i, out var tName, out var tDoc, out _, out _);
                    t.GetTypeAttr(out var pAttr);
                    var attr = Marshal.PtrToStructure<ComTypes.TYPEATTR>(pAttr);
                    t.ReleaseTypeAttr(pAttr);
                    var kind = attr.typekind.ToString().Replace("TKIND_", "").ToLowerInvariant();
                    var row = J.O("name", tName, "kind", kind);
                    if (!string.IsNullOrEmpty(tDoc)) row["doc"] = tDoc;
                    if (attr.typekind == ComTypes.TYPEKIND.TKIND_ENUM)
                    {
                        var vals = new List<object>();
                        for (var v = 0; v < attr.cVars; v++)
                        {
                            t.GetVarDesc(v, out var pv);
                            var vd = Marshal.PtrToStructure<ComTypes.VARDESC>(pv);
                            t.GetDocumentation(vd.memid, out var vn, out _, out _, out _);
                            object value = null;
                            try
                            {
                                value = Marshal.GetObjectForNativeVariant(vd.desc.lpvarValue);
                            }
                            catch (Exception)
                            {
                            }
                            t.ReleaseVarDesc(pv);
                            vals.Add(J.O("name", vn, "value", value is IConvertible c ? (object)Convert.ToDouble(c) : null));
                        }
                        row["values"] = vals;
                    }
                    var funcs = new List<object>();
                    for (var f = 0; f < attr.cFuncs && members < PlasticsMaxMembers; f++)
                    {
                        t.GetFuncDesc(f, out var pf);
                        var fd = Marshal.PtrToStructure<ComTypes.FUNCDESC>(pf);
                        var names = new string[fd.cParams + 1];
                        t.GetNames(fd.memid, names, names.Length, out var got);
                        t.GetDocumentation(fd.memid, out _, out var fDoc, out _, out _);
                        var how = fd.invkind == ComTypes.INVOKEKIND.INVOKE_PROPERTYGET ? "get" : fd.invkind == ComTypes.INVOKEKIND.INVOKE_PROPERTYPUT ? "put"
                            : fd.invkind == ComTypes.INVOKEKIND.INVOKE_PROPERTYPUTREF ? "putref" : "method";
                        t.ReleaseFuncDesc(pf);
                        if (names[0] == null || names[0] == "QueryInterface" || names[0] == "AddRef" || names[0] == "Release" ||
                            names[0] == "GetTypeInfoCount" || names[0] == "GetTypeInfo" || names[0] == "GetIDsOfNames" || names[0] == "Invoke") continue;
                        var fr = J.O("name", names[0], "kind", how, "params", names.Skip(1).Take(Math.Max(0, got - 1)).Cast<object>().ToList());
                        if (!string.IsNullOrEmpty(fDoc)) fr["doc"] = fDoc;
                        funcs.Add(fr);
                        members++;
                    }
                    if (funcs.Count > 0) row["members"] = funcs;
                    outList.Add(row);
                }
                if (members >= PlasticsMaxMembers) outList.Add(J.O("note", $"cut at {PlasticsMaxMembers} members"));
            }
            catch (Exception ex)
            {
                outList.Add(J.O("error", "could not read the type library: " + ex.Message));
            }
            return outList;
        }

        /// <summary>Plastics API interop assemblies near SOLIDWORKS and the Plastics add-in, with their public types and
        /// member names (read without running their code).</summary>
        static List<object> PlasticsInterops(string swFolder, List<Dictionary<string, object>> found)
        {
            var dirs = new List<string>();
            void dir(string p)
            {
                try
                {
                    if (string.IsNullOrEmpty(p)) return;
                    var d = Directory.Exists(p) ? p : Path.GetDirectoryName(p);
                    if (d != null && Directory.Exists(d) && !dirs.Contains(d)) dirs.Add(d);
                }
                catch (Exception)
                {
                }
            }
            dir(swFolder);
            if (!string.IsNullOrEmpty(swFolder)) dir(Path.Combine(Path.GetDirectoryName(swFolder.TrimEnd('\\')) ?? swFolder, "api", "redist"));
            foreach (var f in found)
            {
                var p = J.Str(f, "path");
                dir(p);
                if (!string.IsNullOrEmpty(p)) dir(Path.GetDirectoryName(Path.GetDirectoryName(p) ?? "") ?? "");
            }
            var outList = new List<object>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in dirs)
            {
                string[] files;
                try
                {
                    files = Directory.GetFiles(d, "*.dll", SearchOption.TopDirectoryOnly)
                        .Concat(Directory.Exists(Path.Combine(d, "api")) ? Directory.GetFiles(Path.Combine(d, "api"), "*.dll", SearchOption.AllDirectories) : new string[0])
                        .Where(f => Path.GetFileName(f).IndexOf("plastic", StringComparison.OrdinalIgnoreCase) >= 0
                                    && (Path.GetFileName(f).IndexOf("interop", StringComparison.OrdinalIgnoreCase) >= 0 || Path.GetFileName(f).IndexOf("api", StringComparison.OrdinalIgnoreCase) >= 0))
                        .ToArray();
                }
                catch (Exception)
                {
                    continue;
                }
                foreach (var f in files)
                {
                    if (!seen.Add(f)) continue;
                    var row = J.O("path", f);
                    try
                    {
                        var asm = System.Reflection.Assembly.ReflectionOnlyLoadFrom(f);
                        row["assembly"] = asm.FullName;
                        var types = new List<object>();
                        foreach (var t in asm.GetExportedTypes().Take(400))
                        {
                            var tr = J.O("name", t.FullName, "kind", t.IsInterface ? "interface" : t.IsEnum ? "enum" : t.IsClass ? "class" : "type");
                            if (t.IsEnum)
                                tr["values"] = t.GetFields(BindingFlags.Public | BindingFlags.Static).Select(x => (object)x.Name).ToList();
                            else
                                tr["members"] = t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                                    .Select(mi => (object)$"{mi.Name}({string.Join(", ", mi.GetParameters().Select(pp => pp.Name))})").Take(200).ToList();
                            types.Add(tr);
                        }
                        row["types"] = types;
                    }
                    catch (Exception ex)
                    {
                        row["error"] = "not a .NET assembly that can be read here: " + ex.Message;
                    }
                    outList.Add(row);
                }
            }
            return outList;
        }

        /// <summary>IDispatch, only to reach an object's type information (late bound Plastics API).</summary>
        [ComImport, Guid("00020400-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDispatchInfo
        {
            [PreserveSig] int GetTypeInfoCount(out int count);
            [PreserveSig] int GetTypeInfo(int index, int lcid, out ComTypes.ITypeInfo typeInfo);
        }
    }
}
