using System;
using System.Drawing;
using System.Windows.Forms;

namespace MineManager
{
    /// <summary>
    /// Manual DPI scale for the custom-painted Aero layout. WinForms auto-scaling is
    /// deliberately disabled: every metric below is expressed in 96-DPI units and
    /// multiplied here, so a row that is 24 px at 100% is 36 px at 150% instead of
    /// being scaled twice (once by WinForms and once by the paint code).
    /// </summary>
    internal static class Dpi
    {
        private static float _factor = 0f;

        public static float Factor
        {
            get
            {
                if (_factor <= 0f) ResetFromSystem();
                return _factor <= 0f ? 1f : _factor;
            }
        }

        public static int Scale(int value)
        {
            return (int)Math.Round(value * (double)Factor);
        }

        public static Size Scale(Size value)
        {
            return new Size(Scale(value.Width), Scale(value.Height));
        }

        public static Padding Scale(Padding value)
        {
            return new Padding(Scale(value.Left), Scale(value.Top), Scale(value.Right), Scale(value.Bottom));
        }

        /// <summary>Call once before the first form is created.</summary>
        public static void ResetFromSystem()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                    Set(g.DpiX, g.DpiY);
            }
            catch { _factor = 1f; }
        }

        public static void Set(float dpiX, float dpiY)
        {
            float f = Math.Max(dpiX, dpiY) / 96f;
            if (f < 1f) f = 1f;
            if (f > 4f) f = 4f;
            _factor = f;
        }

        /// <summary>Scales the whole tree once after Windows moves the window to another monitor.</summary>
        public static void ApplyMonitorChange(Control root, float oldDpi, float newDpi)
        {
            if (root == null || oldDpi <= 0f || newDpi <= 0f) return;
            float ratio = newDpi / oldDpi;
            if (ratio < 0.5f || ratio > 2f) return;
            try
            {
                root.Scale(new SizeF(ratio, ratio));
                Set(newDpi, newDpi);
                root.PerformLayout();
                root.Invalidate(true);
            }
            catch { }
        }
    }
}
