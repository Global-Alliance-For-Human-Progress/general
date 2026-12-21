// Paints the terrain function into a picture of any size and scale: sea, land with relief and forest, lakes,
// rivers and country borders. The globe's texture (longitude across, latitude down) and every flat map picture
// from the whole world down to the street are made by this one routine, so they always show the same map.
using System;
using System.Threading.Tasks;

namespace HackerLock
{
    static class TerrainRaster
    {
        static readonly ParallelOptions Par = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
        const int B = 8;                                   // the picture is worked on in blocks of this many pixels

        static readonly int[][] Tint = {
            new int[] { 0, 0, 0 }, new int[] { 3, 4, 4 }, new int[] { -2, -3, -3 }, new int[] { 4, 2, 1 }, new int[] { -1, 1, 2 }
        };

        static int Pack(float r, float g, float b)
        {
            int ir = (int)(r + 0.5f), ig = (int)(g + 0.5f), ib = (int)(b + 0.5f);
            if (ir < 0) ir = 0; else if (ir > 255) ir = 255;
            if (ig < 0) ig = 0; else if (ig > 255) ig = 255;
            if (ib < 0) ib = 0; else if (ib > 255) ib = 255;
            return unchecked((int)0xFF000000) | (ir << 16) | (ig << 8) | ib;
        }

        static float Cl(float v) { return v < 0f ? 0f : v > 1f ? 1f : v; }

        // W by H pixels. lon and lat (radians) are the positions of the pixel corners (W+1 and H+1 of them); mppx and mppy
        // are how many metres a pixel is across and down in each row.
        public static int[] Render(int W, int H, double[] lon, double[] lat, double[] mppx, double[] mppy)
        {
            int W1 = W + 1;
            double[] cLon = new double[W1], sLon = new double[W1], cLat = new double[H + 1], sLat = new double[H + 1];
            for (int c = 0; c <= W; c++) { cLon[c] = Math.Cos(lon[c]); sLon[c] = Math.Sin(lon[c]); }
            for (int r = 0; r <= H; r++) { cLat[r] = Math.Cos(lat[r]); sLat[r] = Math.Sin(lat[r]); }
            double[] cLonC = new double[W], sLonC = new double[W], cLatC = new double[H], sLatC = new double[H], lonC = new double[W], latC = new double[H];
            for (int c = 0; c < W; c++) { lonC[c] = 0.5 * (lon[c] + lon[c + 1]); cLonC[c] = Math.Cos(lonC[c]); sLonC[c] = Math.Sin(lonC[c]); }
            for (int r = 0; r < H; r++) { latC[r] = 0.5 * (lat[r] + lat[r + 1]); cLatC[r] = Math.Cos(latC[r]); sLatC[r] = Math.Sin(latC[r]); }

            float[] e = new float[W1 * (H + 1)];
            int nbx = (W + B - 1) / B, nby = (H + B - 1) / B;

            // the height at the corners of every block
            Parallel.For(0, nby + 1, Par, delegate (int by)
            {
                int r = Math.Min(by * B, H);
                double lod = Math.Max(mppx[Math.Min(r, H - 1)], mppy[Math.Min(r, H - 1)]);
                for (int bx = 0; bx <= nbx; bx++)
                {
                    int c = Math.Min(bx * B, W);
                    e[r * W1 + c] = (float)Terrain.Elev(lon[c], lat[r], cLat[r] * cLon[c], cLat[r] * sLon[c], sLat[r], lod);
                }
            });
            // and between them: worked out where the coast might be, filled in smoothly where it is clearly all land or all sea
            Parallel.For(0, nby, Par, delegate (int by)
            {
                int r0 = by * B, r1 = Math.Min(r0 + B, H);
                double lod = Math.Max(mppx[Math.Min(r0, H - 1)], mppy[Math.Min(r0, H - 1)]);
                int oct = (int)Math.Max(1, Math.Min(22, Math.Log(1.0 / (1.7 * lod * 1.6 / Terrain.R)) / Math.Log(2.03) + 1));
                double lip = 9.0 * oct / Terrain.R;
                for (int bx = 0; bx < nbx; bx++)
                {
                    int c0 = bx * B, c1 = Math.Min(c0 + B, W);
                    float a = e[r0 * W1 + c0], b = e[r0 * W1 + c1], c = e[r1 * W1 + c0], d = e[r1 * W1 + c1];
                    float lo = Math.Min(Math.Min(a, b), Math.Min(c, d)), hi = Math.Max(Math.Max(a, b), Math.Max(c, d));
                    double diag = Math.Sqrt(Math.Pow((c1 - c0) * mppx[Math.Min(r0, H - 1)], 2) + Math.Pow((r1 - r0) * mppy[Math.Min(r0, H - 1)], 2));
                    double margin = lip * diag + 0.004;
                    bool flat = lo > margin + (lod > 30.0 ? 0.45 : 0.02) || hi < -margin;     // seen from high up, high ground has relief to show, so only clearly flat land is skipped; close up all land is flat
                    for (int r = r0; r <= r1; r++)
                    {
                        float ty = r1 > r0 ? (r - r0) / (float)(r1 - r0) : 0f;
                        for (int cc = c0; cc <= c1; cc++)
                        {
                            if ((r == r0 || r == r1) && (cc == c0 || cc == c1)) continue;
                            if (flat)
                            {
                                float tx = c1 > c0 ? (cc - c0) / (float)(c1 - c0) : 0f;
                                e[r * W1 + cc] = (a * (1 - tx) + b * tx) * (1 - ty) + (c * (1 - tx) + d * tx) * ty;
                            }
                            else e[r * W1 + cc] = (float)Terrain.Elev(lon[cc], lat[r], cLat[r] * cLon[cc], cLat[r] * sLon[cc], sLat[r], lod);
                        }
                    }
                }
            });

            int[] px = new int[W * H];
            Parallel.For(0, nby, Par, delegate (int by)
            {
                int r0 = by * B, r1 = Math.Min(r0 + B, H);
                for (int bx = 0; bx < nbx; bx++) Block(W, H, bx * B, Math.Min(bx * B + B, W), r0, r1, e, px, mppx, mppy, cLonC, sLonC, cLatC, sLatC, lonC, latC);
            });
            return px;
        }

        static void Block(int W, int H, int c0, int c1, int r0, int r1, float[] e, int[] px, double[] mppx, double[] mppy,
                          double[] cLonC, double[] sLonC, double[] cLatC, double[] sLatC, double[] lonC, double[] latC)
        {
            int W1 = W + 1;
            // is there any land in this block at all
            bool anyLand = false;
            for (int r = r0; r <= r1 && !anyLand; r++) for (int c = c0; c <= c1; c++) if (e[r * W1 + c] > 0f) { anyLand = true; break; }
            double mpp0 = Math.Max(mppx[r0], mppy[r0]);

            // the country and the nearest border at the corners of the block: when they are the same and far from a border, the whole block is
            int[] reg = new int[4]; double[] bd = new double[4];
            bool sameReg = false, nearBorder = true;
            if (anyLand)
            {
                int[] cs = { c0, c1 - 1, c0, c1 - 1 }, rs = { r0, r0, r1 - 1, r1 - 1 };
                double minBd = 1e18;
                for (int k = 0; k < 4; k++)
                {
                    int c = cs[k], r = rs[k];
                    reg[k] = Terrain.Region(cLatC[r] * cLonC[c], cLatC[r] * sLonC[c], sLatC[r], out bd[k]);
                    if (bd[k] < minBd) minBd = bd[k];
                }
                sameReg = reg[0] == reg[1] && reg[0] == reg[2] && reg[0] == reg[3];
                double diag = Math.Sqrt(Math.Pow((c1 - c0) * mppx[r0], 2) + Math.Pow((r1 - r0) * mppy[r0], 2));
                nearBorder = !(sameReg && minBd > 1.8 * diag + 2.0 * mpp0);
            }
            // rivers that could be in the block
            bool[] riverHere = new bool[3];
            if (anyLand)
            {
                int[] cs = { c0, c1 - 1, c0, c1 - 1, (c0 + c1) / 2 }, rs = { r0, r0, r1 - 1, r1 - 1, (r0 + r1) / 2 };
                double diag = Math.Sqrt(Math.Pow((c1 - c0) * mppx[r0], 2) + Math.Pow((r1 - r0) * mppy[r0], 2));
                for (int k = 0; k < 3; k++)
                {
                    if (k == 1 && mpp0 > 14000) continue;
                    if (k == 2 && mpp0 > 3200) continue;
                    double minR = 1e9;
                    for (int j = 0; j < 5; j++)
                    {
                        int c = cs[j], r = rs[j];
                        double x = cLatC[r] * cLonC[c], y = cLatC[r] * sLonC[c], z = sLatC[r];
                        double v = Math.Abs(Terrain.RiverField(x, y, z, k));
                        if (v < minR) minR = v;
                    }
                    double reach = Terrain.RiverLip(k) * (diag + 2.0 * Math.Max(260.0, 3.0 * mpp0));
                    riverHere[k] = minR < reach;
                }
            }

            double blockWet = double.NaN;      // close up the ground does not change within a block
            for (int r = r0; r < r1; r++)
            {
                double mx = mppx[r], my = mppy[r], mpp = Math.Max(mx, my);
                double lod = mpp;
                for (int c = c0; c < c1; c++)
                {
                    int i = r * W1 + c;
                    float e00 = e[i], e10 = e[i + 1], e01 = e[i + W1], e11 = e[i + W1 + 1];
                    float avg = 0.25f * (e00 + e10 + e01 + e11);
                    float emin = Math.Min(Math.Min(e00, e10), Math.Min(e01, e11)), emax = Math.Max(Math.Max(e00, e10), Math.Max(e01, e11));

                    // the sea
                    float depth = Math.Max(0f, -avg);
                    float shelf = (float)Terrain.Smooth(0.0, 0.035, depth);
                    float sr = 9f + (4f - 9f) * shelf, sg = 28f + (13f - 28f) * shelf, sb = 52f + (28f - 52f) * shelf;
                    if (emax <= 0f) { px[r * W + c] = Pack(sr, sg, sb); continue; }

                    double x = cLatC[r] * cLonC[c], y = cLatC[r] * sLonC[c], z = sLatC[r];
                    // how much of the pixel is land
                    float cov = emin >= 0f ? 1f : Cl(0.5f + avg / (emax - emin + 1e-9f));

                    // the land: higher is lighter, wet is greener, dry is greyer
                    float h = Math.Max(0f, avg - 0.30f);
                    float lr = 23f + 12f * Cl(h / 0.45f), lg = 40f + 14f * Cl(h / 0.45f), lb = 56f + 16f * Cl(h / 0.45f);
                    double wet = blockWet;
                    if (lod <= 50.0) { if (double.IsNaN(blockWet)) blockWet = wet = Terrain.Wet(lonC[c], latC[r], x, y, z, lod); }
                    else wet = Terrain.Wet(lonC[c], latC[r], x, y, z, lod);
                    float wf = (float)Math.Max(-0.5, Math.Min(0.9, wet)) * (1f - Cl(h / 0.5f));
                    if (wf > 0f) { lr += (13f - lr) * wf * 0.62f; lg += (47f - lg) * wf * 0.62f; lb += (46f - lb) * wf * 0.62f; }
                    else { lr += (36f - lr) * -wf * 0.35f; lg += (45f - lg) * -wf * 0.35f; lb += (50f - lb) * -wf * 0.35f; }
                    // fields and woods when it is close enough to see
                    if (lod < 900)
                    {
                        double t1 = Terrain.Noise(0.8 * x * 14000 + 0.6 * y * 14000, -0.6 * x * 14000 + 0.8 * y * 14000, z * 14000 + 7.3, 0x51u) * Terrain.Smooth(900, 300, lod);
                        double t2 = Terrain.Noise(0.36 * x * 90000 - 0.8 * y * 90000 + 0.48 * z * 90000, 0.6 * x * 90000 + 0.64 * z * 90000 - 0.2 * y * 90000, 0.7 * y * 90000 + 0.5 * z * 90000, 0x52u) * Terrain.Smooth(160, 50, lod);
                        float tn = (float)(1.5 * t1 + 0.9 * t2);
                        lr += tn * 0.7f; lg += tn; lb += tn * 0.8f;
                    }
                    // relief, lit from the upper left
                    float dx = (e10 + e11 - e00 - e01) * 0.5f, dy = (e01 + e11 - e00 - e10) * 0.5f;     // change to the east and to the south over a pixel
                    float gx = (float)(dx * 6000.0 / mx), gs = (float)(dy * 6000.0 / my);
                    float shade = (gx + gs) * 0.5f * 380f * (0.3f + 0.7f * Cl((avg - 0.30f) / 0.3f));     // land rising towards the south east faces the light
                    if (shade > 11f) shade = 11f; else if (shade < -11f) shade = -11f;
                    lr += shade; lg += shade * 1.05f; lb += shade * 1.1f;

                    int rg = sameReg ? reg[0] : 0;
                    if (!sameReg || nearBorder)
                    {
                        double bdist; rg = Terrain.Region(x, y, z, out bdist);
                        double halfW = 0.5 * mpp;
                        float bc = Cl((float)((halfW - bdist) / mpp + 0.5)) * 0.42f;
                        int[] t = Tint[rg % 5];
                        lr += t[0]; lg += t[1]; lb += t[2];
                        if (bc > 0f) { lr += (112f - lr) * bc; lg += (152f - lg) * bc; lb += (196f - lb) * bc; }
                    }
                    else { int[] t = Tint[rg % 5]; lr += t[0]; lg += t[1]; lb += t[2]; }

                    // rivers
                    for (int k = 0; k < 3; k++)
                    {
                        if (!riverHere[k] || avg < 0.01f) continue;
                        double rw, rd = Terrain.RiverDist(x, y, z, k, out rw);
                        double halfW = Math.Max(rw * 0.5, (k == 0 ? 0.62 : k == 1 ? 0.5 : 0.42) * mpp);
                        float rc = Cl((float)((halfW - rd) / mpp + 0.5));
                        if (rc <= 0f) continue;
                        float vis = k == 1 ? (float)Terrain.Smooth(14000, 6000, mpp) : k == 2 ? (float)Terrain.Smooth(3200, 1200, mpp) : 1f;
                        vis *= 1f - Cl((h - 0.30f) / 0.25f);
                        rc *= 0.62f * vis;
                        lr += (30f - lr) * rc; lg += (86f - lg) * rc; lb += (156f - lb) * rc;
                    }
                    px[r * W + c] = Pack(sr + (lr - sr) * cov, sg + (lg - sg) * cov, sb + (lb - sb) * cov);
                }
            }
        }
    }
}
