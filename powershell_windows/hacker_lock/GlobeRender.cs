// A spinning globe. The world is painted once (by TerrainRaster, like every flat map) into a flat picture (longitude across, latitude down); every
// frame each pixel of the globe's disc just picks its colour from that picture, shifted along by the spin. All
// the geometry (which pixel is which longitude and latitude, how dark the edge is) is worked out once, so a
// frame costs a few milliseconds.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace HackerLock
{
    class GlobeRender
    {
        public readonly int R, D;
        public readonly float Tilt;            // radians: the north pole leans towards the viewer
        const int TW = 4096, TH = 2048;
        readonly int[] tex = new int[TW * TH];
        readonly int[] col0, row;
        readonly byte[] shade;
        readonly int[] dst;
        readonly Bitmap bmp;
        readonly float cosT, sinT;

        public Bitmap Image { get { return bmp; } }

        public GlobeRender(WorldData w, int radius, float tiltDeg)
        {
            R = radius; D = 2 * R; Tilt = tiltDeg * (float)Math.PI / 180f;
            cosT = (float)Math.Cos(Tilt); sinT = (float)Math.Sin(Tilt);
            col0 = new int[D * D]; row = new int[D * D]; shade = new byte[D * D]; dst = new int[D * D];
            bmp = new Bitmap(D, D, PixelFormat.Format32bppPArgb);
            BuildTexture(w);
            BuildLut();
        }

        // ------------------------------------------------------------------ the flat picture of the world

        void BuildTexture(WorldData w)
        {
            // the same terrain painter as the flat map (TerrainRaster), longitude across and latitude down
            double[] lon = new double[TW + 1], lat = new double[TH + 1], mx = new double[TH], my = new double[TH];
            for (int c = 0; c <= TW; c++) lon[c] = (c / (double)TW - 0.5) * 2 * Math.PI;
            for (int r = 0; r <= TH; r++) lat[r] = (0.5 - r / (double)TH) * Math.PI;
            for (int r = 0; r < TH; r++) { mx[r] = Terrain.R * Math.Cos(0.5 * (lat[r] + lat[r + 1])) * 2 * Math.PI / TW; my[r] = Terrain.R * Math.PI / TH; }
            int[] px = TerrainRaster.Render(TW, TH, lon, lat, mx, my);
            using (Bitmap tb = new Bitmap(TW, TH, PixelFormat.Format32bppPArgb))
            {
                BitmapData d0 = tb.LockBits(new Rectangle(0, 0, TW, TH), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(px, 0, d0.Scan0, px.Length);
                tb.UnlockBits(d0);
                using (Graphics g = Graphics.FromImage(tb))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    // graticule
                    using (Pen grid = new Pen(Color.FromArgb(40, 110, 160, 210), 1.0f))
                    {
                        for (int lo = -180; lo <= 180; lo += 15) { float x = Tx(lo); g.DrawLine(grid, x, 0, x, TH); }
                        for (int la = -75; la <= 75; la += 15) { float y = Ty(la); g.DrawLine(grid, 0, y, TW, y); }
                    }
                    // the cities, lit by their devices (the flat map draws them the same way, a pixel of this picture being a few pixels there)
                    foreach (WCity c in w.Cities)
                        MapPainter.DrawDot(g, Tx(c.Lon), Ty(c.Lat), MapPainter.DotRadius(c), c.Home, MapPainter.DotAlpha(c));
                }
                BitmapData d = tb.LockBits(new Rectangle(0, 0, TW, TH), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(d.Scan0, tex, 0, tex.Length);
                tb.UnlockBits(d);
            }
        }

        static float Tx(double lon) { return (float)((lon + 180.0) / 360.0 * TW); }
        static float Ty(double lat) { return (float)((90.0 - lat) / 180.0 * TH); }

        // which longitude and latitude each pixel of the disc is, and how dark it is
        void BuildLut()
        {
            for (int y = 0; y < D; y++)
                for (int x = 0; x < D; x++)
                {
                    int i = y * D + x;
                    float nx = (x + 0.5f - R) / R, ny = -(y + 0.5f - R) / R;
                    float r2 = nx * nx + ny * ny;
                    if (r2 >= 1f) { row[i] = -1; continue; }
                    float nz = (float)Math.Sqrt(1f - r2);
                    float by = ny * cosT + nz * sinT, bz = -ny * sinT + nz * cosT, bx = nx;
                    double lat = Math.Asin(Math.Max(-1f, Math.Min(1f, by)));
                    double lon = Math.Atan2(bx, bz);
                    row[i] = Math.Max(0, Math.Min(TH - 1, (int)((0.5 - lat / Math.PI) * TH)));
                    col0[i] = (int)((lon / (2.0 * Math.PI) + 0.5) * TW);
                    // lit from the upper left, dark at the edge
                    float lit = 0.62f + 0.38f * (float)Math.Pow(nz, 0.55);
                    float side = 0.92f + 0.08f * (-nx * 0.5f + ny * 0.5f);
                    shade[i] = (byte)Math.Max(0, Math.Min(255, 255f * lit * side));
                }
        }

        // draw the globe turned by spin radians
        public void Render(double spin)
        {
            int shift = (int)Math.Round(spin / (2.0 * Math.PI) * TW);
            int mask = TW - 1;
            for (int i = 0; i < dst.Length; i++)
            {
                int rw = row[i];
                if (rw < 0) { dst[i] = unchecked((int)0xFF000000); continue; }
                int c = tex[rw * TW + ((col0[i] + shift) & mask)];
                int s = shade[i] + 1;
                int rb = (((c & 0x00FF00FF) * s) >> 8) & 0x00FF00FF;
                int g = (((c & 0x0000FF00) * s) >> 8) & 0x0000FF00;
                // a blue haze on the rim
                int rim = 256 - s;
                if (rim > 120) { rb += ((rim - 120) >> 3); g += ((rim - 120) >> 1) << 8; }
                dst[i] = unchecked((int)0xFF000000) | (rb & 0x00FF00FF) | (g & 0x0000FF00);
            }
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, D, D), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            Marshal.Copy(dst, 0, d.Scan0, dst.Length);
            bmp.UnlockBits(d);
        }

        // where a place is on the screen: unit coordinates (x right, y up, z towards the viewer; visible when z > 0)
        public void Project(double latDeg, double lonDeg, double spin, out float vx, out float vy, out float vz)
        {
            double lat = latDeg * Math.PI / 180.0, lon = lonDeg * Math.PI / 180.0 - spin;
            double bx = Math.Cos(lat) * Math.Sin(lon), by = Math.Sin(lat), bz = Math.Cos(lat) * Math.Cos(lon);
            vx = (float)bx;
            vy = (float)(by * cosT - bz * sinT);
            vz = (float)(by * sinT + bz * cosT);
        }

        // the vertical position (-1 to 1) on the disc of the middle of the globe's view at a latitude, for centring a place
        public float LatToY(double latDeg)
        {
            double lat = latDeg * Math.PI / 180.0;
            return (float)(Math.Sin(lat) * cosT - Math.Cos(lat) * sinT);
        }
    }
}
