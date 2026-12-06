using System;
using System.Collections.Generic;
using System.Linq;
using OpenSketch.Sw.Core;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace OpenSketch.Sw
{
    /// <summary>
    /// The drawing's dimensioning standard ("drafting", resolved on the server: sw_tools.drafting): the base standard
    /// (ISO by default; AS 1100 follows ISO 129-1), the first dimension line 10 mm from the outline and each next one
    /// 8 mm further, dimension and extension lines broken 3 mm where they cross, a 1 mm gap between the outline and an
    /// extension line which runs 2 mm past its dimension line, 3.5 mm text, closed filled arrows 3 mm long and 1 mm
    /// wide, no trailing zeros, leading zeros shown. Each setting is written to the drawing's Document Properties for
    /// every dimension type that has its own copy (linear, diameter, radius, angle...) and read back, so the reply
    /// says what SOLIDWORKS holds. Auto Arrange then spaces the dimensions by these offsets.
    /// </summary>
    public sealed partial class Commands
    {
        static readonly swUserPreferenceOption_e[] DimScopes =
        {
            swUserPreferenceOption_e.swDetailingNoOptionSpecified, swUserPreferenceOption_e.swDetailingDimension,
            swUserPreferenceOption_e.swDetailingLinearDimension, swUserPreferenceOption_e.swDetailingDiameterDimension,
            swUserPreferenceOption_e.swDetailingRadiusDimension, swUserPreferenceOption_e.swDetailingAngleDimension,
            swUserPreferenceOption_e.swDetailingOrdinateDimension, swUserPreferenceOption_e.swDetailingChamferDimension,
            swUserPreferenceOption_e.swDetailingHoleDimension, swUserPreferenceOption_e.swDetailingArcLengthDimension,
        };

        /// <summary>Writes the standard into the drawing's Document Properties; one row per setting with what was asked
        /// and what SOLIDWORKS reads back (mm).</summary>
        static List<object> ApplyDrafting(IModelDoc2 m, Dictionary<string, object> d)
        {
            var rows = new List<object>();
            if (d == null) return rows;
            var ext = m.Extension;
            var baseStd = J.Str(d, "base", "ISO");
            if (baseStd != "keep")
            {
                var std = baseStd switch
                {
                    "ANSI" => swDetailingStandard_e.swDetailingStandardANSI,
                    "DIN" => swDetailingStandard_e.swDetailingStandardDIN,
                    "JIS" => swDetailingStandard_e.swDetailingStandardJIS,
                    "BS" => swDetailingStandard_e.swDetailingStandardBS,
                    "GB" => swDetailingStandard_e.swDetailingStandardGB,
                    _ => swDetailingStandard_e.swDetailingStandardISO,
                };
                var ok = ext.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swDetailingDimensionStandard,
                                                      (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified, (int)std);
                var back = ext.GetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swDetailingDimensionStandard,
                                                        (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified);
                rows.Add(J.O("setting", "base standard", "asked", baseStd, "ok", ok && back == (int)std));
            }
            void dbl(string what, string key, swUserPreferenceDoubleValue_e pref)
            {
                if (!J.Has(d, key)) return;
                var mm = J.Num(d, key);
                var any = false;
                double? back = null;
                foreach (var scope in DimScopes)
                {
                    try
                    {
                        if (ext.SetUserPreferenceDouble((int)pref, (int)scope, mm * Units.M)) any = true;
                        var v = ext.GetUserPreferenceDouble((int)pref, (int)scope);
                        if (v > 0 && (back == null || Math.Abs(v - mm * Units.M) < Math.Abs(back.Value - mm * Units.M))) back = v;
                    }
                    catch (Exception)
                    {
                    }
                }
                var got = back.HasValue ? Math.Round(back.Value / Units.M, 3) : (double?)null;
                rows.Add(J.O("setting", what, "asked", mm, "read_back", got, "ok", any && got.HasValue && Math.Abs(got.Value - mm) < 1e-3));
            }
            dbl("first dimension from the outline", "first_offset", swUserPreferenceDoubleValue_e.swDetailingObjectToDimOffset);
            dbl("spacing between dimension lines", "spacing", swUserPreferenceDoubleValue_e.swDetailingDimToDimOffset);
            dbl("break where lines cross", "break_gap", swUserPreferenceDoubleValue_e.swDetailingDimBreakGap);
            dbl("extension line gap from the outline", "extension_gap", swUserPreferenceDoubleValue_e.swDetailingWitnessLineGap);
            dbl("extension line past the dimension line", "extension_beyond", swUserPreferenceDoubleValue_e.swDetailingWitnessLineExtension);
            dbl("dimension text height", "text_height", swUserPreferenceDoubleValue_e.swDetailingDimFontHeight);
            dbl("arrow width", "arrow_width", swUserPreferenceDoubleValue_e.swDetailingArrowHeight);
            dbl("arrow length", "arrow_length", swUserPreferenceDoubleValue_e.swDetailingArrowWidth);
            // break every crossing, not only around arrows
            if (J.Has(d, "break_gap"))
            {
                try
                {
                    ext.SetUserPreferenceToggle((int)swUserPreferenceToggle_e.swDetailingDimBreakAroundArrow,
                                                (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified, false);
                }
                catch (Exception)
                {
                }
            }
            if (J.Has(d, "trailing_zeros"))
            {
                var tz = J.Bool(d, "trailing_zeros") ? swDetailingDimTrailingZero_e.swDimShowTrailingZeroes : swDetailingDimTrailingZero_e.swDimRemoveTrailingZeroes;
                var ok = ext.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swDetailingDimTrailingZero,
                                                      (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified, (int)tz);
                rows.Add(J.O("setting", "trailing zeros", "asked", J.Bool(d, "trailing_zeros") ? "show" : "remove", "ok", ok));
            }
            if (J.Has(d, "leading_zeros"))
            {
                var lz = J.Bool(d, "leading_zeros") ? swDetailingLeadingZero_e.swLeadingZero_Show : swDetailingLeadingZero_e.swLeadingZero_DoNotShow;
                var ok = ext.SetUserPreferenceInteger((int)swUserPreferenceIntegerValue_e.swDetailingLeadingZero,
                                                      (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified, (int)lz);
                rows.Add(J.O("setting", "leading zeros", "asked", J.Bool(d, "leading_zeros") ? "show" : "hide", "ok", ok));
            }
            return rows;
        }
    }
}
