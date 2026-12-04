using System;
using System.Globalization;
using UnityEngine;

namespace RubberbandRacing.UI
{
    /// <summary>Text formatting for the race HUD (pure).</summary>
    public static class HudFormat
    {
        public const string NoTime = "-:--.---";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>A number in the invariant culture (a decimal point on every machine).</summary>
        public static string Num(double v, string format) => v.ToString(format, Inv);

        /// <summary>Gap behind a finisher: "+1.234".</summary>
        public static string Gap(double seconds) => "+" + Num(Math.Max(0, seconds), "0.000");

        /// <summary>m:ss.fff, or <see cref="NoTime"/> for a negative time.</summary>
        public static string Time(double t)
        {
            if (t < 0 || double.IsNaN(t)) return NoTime;
            long ms = (long)Math.Round(t * 1000.0);
            long m = ms / 60000;
            double s = (ms - m * 60000) / 1000.0;
            return m + ":" + s.ToString("00.000", Inv);
        }

        /// <summary>Signed delta with a real minus sign: "+0.123" / "−1.050"; empty for NaN.</summary>
        public static string Delta(double d)
        {
            if (double.IsNaN(d)) return "";
            double r = Math.Round(d, 3);
            return (r > 0 ? "+" : r < 0 ? "−" : "±") + Math.Abs(r).ToString("0.000", Inv);
        }

        /// <summary>Gap to the car ahead in the tower: whole laps when lapped, otherwise metres.</summary>
        public static string GapMetres(float behind, float lapLength)
        {
            if (lapLength > 0f && behind >= lapLength)
            {
                int laps = Mathf.FloorToInt(behind / lapLength);
                return laps == 1 ? "+1 LAP" : $"+{laps} LAPS";
            }
            return "+" + Mathf.Max(0f, behind).ToString("0", Inv) + " m";
        }

        /// <summary>English ordinal suffix for a position (1 → "ST").</summary>
        public static string Ordinal(int n)
        {
            int t = n % 100;
            if (t >= 11 && t <= 13) return "TH";
            return (n % 10) switch { 1 => "ST", 2 => "ND", 3 => "RD", _ => "TH" };
        }
    }
}
