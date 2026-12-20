// A spinning globe. The world is painted once into a flat picture (longitude across, latitude down); every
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
            using (Bitmap tb = new Bitmap(TW, TH, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(tb))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (LinearGradientBrush sea = new LinearGradientBrush(new Rectangle(0, 0, TW, TH), Color.FromArgb(4, 14, 30), Color.FromArgb(3, 10, 22), LinearGradientMode.Vertical)) g.FillRectangle(sea, 0, 0, TW, TH);
                    // graticule
                    using (Pen grid = new Pen(Color.FromArgb(40, 110, 160, 210), 1.2f))
                    {
                        for (int lon = -180; lon <= 180; lon += 15) { float x = Tx(lon); g.DrawLine(grid, x, 0, x, TH); }
                        for (int lat = -75; lat <= 75; lat += 15) { float y = Ty(lat); g.DrawLine(grid, 0, y, TW, y); }
                    }
                    Color[] land = { Color.FromArgb(24, 40, 56), Color.FromArgb(27, 44, 60), Color.FromArgb(22, 37, 53), Color.FromArgb(28, 42, 57), Color.FromArgb(23, 41, 58) };
                    SolidBrush[] lb = new SolidBrush[land.Length];
                    for (int i = 0; i < lb.Length; i++) lb[i] = new SolidBrush(land[i]);
                    using (Pen border = new Pen(Color.FromArgb(150, 110, 150, 190), 1.4f))
                        foreach (WCountry c in w.Countries)
                            foreach (WPiece p in c.Pieces)
                            {
                                if (p.X.Length < 3 || (p.MaxX - p.MinX) < 20000f) continue;
                                PointF[] pts = new PointF[p.X.Length];
                                for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(Tx(Merc.Lon(p.X[i])), Ty(Merc.Lat(p.Y[i])));
                                g.FillPolygon(lb[c.Shade], pts);
                                g.DrawPolygon(border, pts);
                            }
                    foreach (SolidBrush b in lb) b.Dispose();
                    using (SolidBrush water = new SolidBrush(Color.FromArgb(5, 14, 28)))
                        foreach (WPiece p in w.Lakes)
                        {
                            if (p.X.Length < 3 || (p.MaxX - p.MinX) < 60000f) continue;
                            PointF[] pts = new PointF[p.X.Length];
                            for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(Tx(Merc.Lon(p.X[i])), Ty(Merc.Lat(p.Y[i])));
                            g.FillPolygon(water, pts);
                        }
                    // the cities, lit by their devices
                    foreach (WCity c in w.Cities)
                    {
                        if (c.Pop < 400000 && !c.Home) continue;
                        float x = Tx(c.Lon), y = Ty(c.Lat);
                        float r = (float)Math.Max(3.0, Math.Min(11.0, Math.Log10(Math.Max(1000, c.Pop)) * 1.7 - 5.5));
                        using (SolidBrush glow = new SolidBrush(Color.FromArgb(c.Home ? 80 : 34, 90, 230, 205))) g.FillEllipse(glow, x - r * 2.2f, y - r * 2.2f, r * 4.4f, r * 4.4f);
                        using (SolidBrush dot = new SolidBrush(Color.FromArgb(235, 130, 245, 220))) g.FillEllipse(dot, x - r * 0.55f, y - r * 0.55f, r * 1.1f, r * 1.1f);
                    }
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
                    float lit = 0.45f + 0.55f * (float)Math.Pow(nz, 0.55);
                    float side = 0.85f + 0.15f * (-nx * 0.5f + ny * 0.5f);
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
