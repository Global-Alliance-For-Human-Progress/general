// The one map. The whole planet is a made up but realistic world: a single function of position (coasts, lakes,
// relief, rivers, forest, country borders) that is sampled the same way for the globe, the flat world map, the
// region and the street, so every zoom shows the same land. It is deterministic (a fixed seed), so the world is
// the same every time. Nothing here is real: the continents only lie roughly where Earth's do, so the regions
// of the world (Asia, Europe, ...) still make sense.
using System;
using System.Threading.Tasks;

namespace HackerLock
{
    static class Terrain
    {
        public const double R = 6378137.0;
        public const double Thr = 0.0;                    // sea level of the coast field (tuned for about 30% land)
        const uint S1 = 0x9e3779b1, S2 = 0x85ebca6b, S3 = 0xc2b2ae35, S4 = 0x27d4eb2f, S5 = 0x165667b1, S6 = 0xd3a2646c;

        // ------------------------------------------------------------------ noise

        static readonly double[] GX = { 1, -1, 1, -1, 1, -1, 1, -1, 0, 0, 0, 0, 1, -1, 0, 0 };
        static readonly double[] GY = { 1, 1, -1, -1, 0, 0, 0, 0, 1, -1, 1, -1, 1, 1, -1, -1 };
        static readonly double[] GZ = { 0, 0, 0, 0, 1, 1, -1, -1, 1, 1, -1, -1, 0, 0, 1, -1 };

        static int Hs(int x, int y, int z, uint s)
        {
            uint h = unchecked((uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ s);
            h = unchecked((h ^ (h >> 13)) * 1274126177u);
            h ^= h >> 16;
            return (int)(h & 15);
        }

        // smooth gradient noise, about -1 to 1, one lattice cell per unit
        public static double Noise(double x, double y, double z, uint s)
        {
            const double O = 4194304.0;
            double ax = x + O, ay = y + O, az = z + O;
            int xi = (int)ax, yi = (int)ay, zi = (int)az;
            double fx = ax - xi, fy = ay - yi, fz = az - zi;
            xi -= 4194304; yi -= 4194304; zi -= 4194304;
            double u = fx * fx * fx * (fx * (fx * 6 - 15) + 10), v = fy * fy * fy * (fy * (fy * 6 - 15) + 10), w = fz * fz * fz * (fz * (fz * 6 - 15) + 10);
            double fx1 = fx - 1, fy1 = fy - 1, fz1 = fz - 1;
            int g0 = Hs(xi, yi, zi, s), g1 = Hs(xi + 1, yi, zi, s), g2 = Hs(xi, yi + 1, zi, s), g3 = Hs(xi + 1, yi + 1, zi, s);
            int g4 = Hs(xi, yi, zi + 1, s), g5 = Hs(xi + 1, yi, zi + 1, s), g6 = Hs(xi, yi + 1, zi + 1, s), g7 = Hs(xi + 1, yi + 1, zi + 1, s);
            double a = GX[g0] * fx + GY[g0] * fy + GZ[g0] * fz, b = GX[g1] * fx1 + GY[g1] * fy + GZ[g1] * fz;
            double c = GX[g2] * fx + GY[g2] * fy1 + GZ[g2] * fz, d = GX[g3] * fx1 + GY[g3] * fy1 + GZ[g3] * fz;
            double e = GX[g4] * fx + GY[g4] * fy + GZ[g4] * fz1, f = GX[g5] * fx1 + GY[g5] * fy + GZ[g5] * fz1;
            double g = GX[g6] * fx + GY[g6] * fy1 + GZ[g6] * fz1, h = GX[g7] * fx1 + GY[g7] * fy1 + GZ[g7] * fz1;
            double x1 = a + (b - a) * u, x2 = c + (d - c) * u, x3 = e + (f - e) * u, x4 = g + (h - g) * u;
            double y1 = x1 + (x2 - x1) * v, y2 = x3 + (x4 - x3) * v;
            return (y1 + (y2 - y1) * w) * 1.15;
        }

        // fractal noise: freq cells across the unit sphere at the first octave, each next octave twice as fine and
        // turned, stopping once a cell is smaller than minCell (in unit lengths)
        public static double Fbm(double x, double y, double z, double freq, int oct, double gain, uint seed, double minCell)
        {
            double sum = 0, amp = 1;
            x *= freq; y *= freq; z *= freq;
            for (int i = 0; i < oct; i++)
            {
                double wt = i > 0 ? Smooth(minCell, 2.0 * minCell, 1.0 / freq) : 1.0;
                if (wt <= 0) break;
                sum += amp * wt * Noise(x, y, z, seed + (uint)i * 0x632be5abu);
                double nx = 0.80 * y + 0.60 * z, ny = -0.80 * x + 0.36 * y - 0.48 * z, nz = -0.60 * x - 0.48 * y + 0.64 * z;
                x = nx * 2.03; y = ny * 2.03; z = nz * 2.03;
                freq *= 2.03; amp *= gain;
            }
            return sum;
        }

        public static double Smooth(double a, double b, double x) { double t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        public static void Vec(double lon, double lat, out double x, out double y, out double z)
        {
            double cl = Math.Cos(lat);
            x = cl * Math.Cos(lon); y = cl * Math.Sin(lon); z = Math.Sin(lat);
        }

        // ------------------------------------------------------------------ where the continents are (a smooth bias, so the world has Earth's layout)

        // A very coarse sketch of where the land is, in bands of 5 degrees of latitude (the south edge of each band, then the
        // stretches of longitude that are land). It is blurred and then roughened with fractal noise, so the coasts, seas and
        // islands are made up, but the continents lie where a reader expects them.
        static readonly string[] Bands = {
            "80|-80,-14", "75|-100,-64;-60,-14;10,28;95,106",
            "70|-165,-140;-135,-62;-58,-20;15,32;52,66;68,80;86,113;112,178",
            "65|-180,-62;-54,-26;12,180",
            "60|-180,-170;-165,-94;-84,-60;-53,-38;-24,-13;5,17;24,180",
            "55|-162,-152;-136,-96;-80,-56;-46,-42;-7,-1;5,18;21,136;156,163",
            "50|-135,-90;-82,-53;-10,2;3,144;156,163",
            "45|-125,-53;-5,144",
            "40|-125,-66;-9.5,29;40,48;54,131;139,146",
            "35|-124,-74;-9.5,0;8,10;13,19;20,24;26,49;54,122;125,130;132,141",
            "30|-118,-77;-10,122;126,129;130,137",
            "25|-116,-113;-112,-97;-83,-80;-17,34;36,49;55,122",
            "20|-112,-109;-107,-97;-90,-86;-85,-74;-17,34;38,60;68,122",
            "15|-105,-83;-78,-68;-67,-65;-17,38;42,60;73,86;94,106;108,111;120,123",
            "10|-92,-83;-17,40;43,52;74,80;97,109;121,126",
            "5|-85,-52;-13,51;76,79.5;80,82;95,98;98,101.5;104,108;116,119.5;122,127",
            "0|-79,-50;9,45;95,104;109,118",
            "-5|-81,-35;9,42;99,106;110,117;119,123;131,150",
            "-10|-80,-35;12,40;102,115;120,125;138,150",
            "-15|-77,-37;13,41;47,50;123,137;141,144",
            "-20|-72,-39;12,38;44,50;122,137;141,147",
            "-25|-71,-40;14,36;43,48;114,153",
            "-30|-71,-47;15,33;113,154",
            "-35|-72,-54;17,32;115,152",
            "-40|-74,-58;141,150;173,178",
            "-45|-74,-64;144,148;167,176",
            "-50|-75,-66;166,171",
            "-55|-75,-65",
            "-65|-65,-55",
            "-70|-180,180", "-75|-180,180", "-80|-180,180", "-85|-180,180"
        };
        const int CW = 720, CH = 360;
        static readonly float[] cont = new float[(CW + 1) * (CH + 1)];

        static Terrain()
        {
            // the sketch as a picture, half a degree to a cell
            float[] m = new float[CW * CH];
            foreach (string band in Bands)
            {
                int bar = band.IndexOf('|');
                int lat0 = int.Parse(band.Substring(0, bar), System.Globalization.CultureInfo.InvariantCulture);
                foreach (string iv in band.Substring(bar + 1).Split(';'))
                {
                    string[] ab = iv.Split(',');
                    double lo = double.Parse(ab[0], System.Globalization.CultureInfo.InvariantCulture), hi = double.Parse(ab[1], System.Globalization.CultureInfo.InvariantCulture);
                    for (int r = 0; r < CH; r++)
                    {
                        double la = 90.0 - (r + 0.5) * 0.5;
                        if (la < lat0 || la >= lat0 + 5) continue;
                        for (int c = 0; c < CW; c++)
                        {
                            double lo2 = -180.0 + (c + 0.5) * 0.5;
                            if (lo2 >= lo && lo2 < hi) m[r * CW + c] = 1f;
                        }
                    }
                }
            }
            // blurred, wrapping round in longitude
            const int rad = 16; const double sg = 5.0;
            float[] k = new float[2 * rad + 1]; float ks = 0f;
            for (int i = -rad; i <= rad; i++) { k[i + rad] = (float)Math.Exp(-i * i / (2 * sg * sg)); ks += k[i + rad]; }
            for (int i = 0; i < k.Length; i++) k[i] /= ks;
            float[] t = new float[CW * CH], u = new float[CW * CH];
            for (int r = 0; r < CH; r++)
                for (int c = 0; c < CW; c++)
                {
                    float sum = 0f;
                    for (int i = -rad; i <= rad; i++) sum += k[i + rad] * m[r * CW + ((c + i) % CW + CW) % CW];
                    t[r * CW + c] = sum;
                }
            for (int r = 0; r < CH; r++)
                for (int c = 0; c < CW; c++)
                {
                    float sum = 0f;
                    for (int i = -rad; i <= rad; i++) { int rr = Math.Max(0, Math.Min(CH - 1, r + i)); sum += k[i + rad] * t[rr * CW + c]; }
                    u[r * CW + c] = sum;
                }
            for (int r = 0; r <= CH; r++)
                for (int c = 0; c <= CW; c++)
                {
                    int rr = Math.Min(r, CH - 1), cc = c % CW;
                    cont[r * (CW + 1) + c] = (u[rr * CW + cc] - 0.5f) * 2.2f;
                }
        }

        static double Continents(double lon, double lat)
        {
            double fx = (lon / (2 * Math.PI) + 0.5) * CW, fy = (0.5 - lat / Math.PI) * CH;
            if (fx < 0) fx = 0; if (fx > CW - 1e-6) fx = CW - 1e-6; if (fy < 0) fy = 0; if (fy > CH - 1e-6) fy = CH - 1e-6;
            int ix = (int)fx, iy = (int)fy; double tx = fx - ix, ty = fy - iy;
            int i0 = iy * (CW + 1) + ix;
            return (cont[i0] * (1 - tx) + cont[i0 + 1] * tx) * (1 - ty) + (cont[i0 + CW + 1] * (1 - tx) + cont[i0 + CW + 2] * tx) * ty;
        }

        // ------------------------------------------------------------------ the land

        static double CellsFor(double lodMetres) { return lodMetres * 1.6 / R; }   // smallest feature worth drawing, in unit lengths

        // Height above sea level (negative: water, lakes included). Features smaller than lodMetres are left out.
        public static double Elev(double lon, double lat, double x, double y, double z, double lodMetres)
        {
            double minCell = CellsFor(lodMetres);
            double bias = Continents(lon, lat);
            double wx = Noise(x * 1.9, y * 1.9, z * 1.9, S1) * 0.17, wy = Noise(x * 1.9 + 9.3, y * 1.9, z * 1.9, S2) * 0.17, wz = Noise(x * 1.9, y * 1.9 + 4.1, z * 1.9, S3) * 0.17;
            double qx = x + wx, qy = y + wy, qz = z + wz;
            // the shape of the land: the big continents from the sketch, then fractal noise. The fine detail (below about 6 km) is
            // only kept near the coast, so the countryside and the cities are gentle and only the coasts are ragged.
            double e = bias * 0.62 - Thr;
            double nx0 = (0.80 * qy + 0.60 * qz) * 5.5, ny0 = (-0.80 * qx + 0.36 * qy - 0.48 * qz) * 5.5, nz0 = (-0.60 * qx - 0.48 * qy + 0.64 * qz) * 5.5, fq0 = 5.5, a0 = 0.30;
            int io = 0;
            for (; io < 8; io++)
            {
                double wt0 = io > 0 ? Smooth(minCell, 2.0 * minCell, 1.0 / fq0) : 1.0;
                if (wt0 <= 0) break;
                e += a0 * wt0 * Noise(nx0, ny0, nz0, S4 + (uint)io * 0x632be5abu);
                double mx = 0.80 * ny0 + 0.60 * nz0, my = -0.80 * nx0 + 0.36 * ny0 - 0.48 * nz0, mz = -0.60 * nx0 - 0.48 * ny0 + 0.64 * nz0;
                nx0 = mx * 2.03; ny0 = my * 2.03; nz0 = mz * 2.03; fq0 *= 2.03; a0 *= 0.60;
            }
            double fw = Math.Exp(-(e * e) / (2.0 * 0.06 * 0.06));
            for (; io < 26 && fw > 0.01; io++)
            {
                double wt1 = Smooth(minCell, 2.0 * minCell, 1.0 / fq0);
                if (wt1 <= 0) break;
                e += a0 * fw * wt1 * Noise(nx0, ny0, nz0, S4 + (uint)io * 0x632be5abu);
                double mx = 0.80 * ny0 + 0.60 * nz0, my = -0.80 * nx0 + 0.36 * ny0 - 0.48 * nz0, mz = -0.60 * nx0 - 0.48 * ny0 + 0.64 * nz0;
                nx0 = mx * 2.03; ny0 = my * 2.03; nz0 = mz * 2.03; fq0 *= 2.03; a0 *= 0.60;
            }
            if (e <= 0) return e;
            // mountains: ridged noise on the high ground, with a shape of its own so they form ranges (nothing finer than a few hundred metres)
            double rg = 0, amp = 1, fq = 5.5, rx = (-0.60 * qx - 0.48 * qy + 0.64 * qz) * 5.5, ry = (0.80 * qy + 0.60 * qz) * 5.5, rz = (-0.80 * qx + 0.36 * qy - 0.48 * qz) * 5.5;
            double mcell = Math.Max(minCell * 2.5, 300.0 / R);
            for (int i = 0; i < 9; i++)
            {
                double wt2 = i > 0 ? Smooth(mcell, 2.0 * mcell, 1.0 / fq) : 1.0;
                if (wt2 <= 0) break;
                double n = 1.0 - Math.Abs(Noise(rx, ry, rz, S5 + (uint)i * 0x9e3779b1u));
                rg += amp * wt2 * n * n;
                double nx = 0.80 * ry + 0.60 * rz, ny = -0.80 * rx + 0.36 * ry - 0.48 * rz, nz = -0.60 * rx - 0.48 * ry + 0.64 * rz;
                rx = nx * 2.1; ry = ny * 2.1; rz = nz * 2.1; fq *= 2.1; amp *= 0.42;
            }
            double range = 0.5 + 0.5 * Noise(qx * 2.6, qy * 2.6, qz * 2.6, S6);
            e += 0.16 * rg * range * Smooth(0.0, 0.18, e);
            // lakes: low ground that is wet
            double lk = Fbm(x, y, z, 11, 3, 0.55, S3 ^ S5, minCell);
            if (lk > 0.50 && e < 0.50)
            {
                double lakeE = (0.62 - lk) * 0.5;
                if (lakeE < e) e = lakeE;
            }
            return e;
        }

        public static double Elev(double lon, double lat, double lodMetres)
        {
            double x, y, z; Vec(lon, lat, out x, out y, out z);
            return Elev(lon, lat, x, y, z, lodMetres);
        }

        // wet ground is greener, dry ground greyer (-1 to 1)
        public static double Wet(double lon, double lat, double x, double y, double z, double lodMetres)
        {
            double minCell = CellsFor(lodMetres);
            double w = 0.55 * Noise(x * 3.1, y * 3.1, z * 3.1, S2 ^ S4) + 0.30 * Noise(x * 9.7, y * 9.7, z * 9.7, S3 ^ S6) * 1.0;
            if (minCell < 1.0 / 31) w += 0.2 * Noise(x * 31, y * 31, z * 31, S1 ^ S6);
            double al = Math.Abs(lat) * 180 / Math.PI - 24.0;
            w -= 0.55 * Math.Exp(-al * al / 90.0);
            return w;
        }

        // ------------------------------------------------------------------ rivers

        static readonly double[] RiverFreq = { 3.4, 15.0, 58.0 };
        static readonly double[] RiverWidth = { 190.0, 52.0, 14.0 };
        static readonly uint[] RiverSeed = { 0xa3c59ac3u, 0x71d83b1fu, 0x4be1a057u };
        public static double RiverLip(int which) { return 9.0 * RiverFreq[which] / R; }

        public static double RiverField(double x, double y, double z, int k)
        {
            double f = RiverFreq[k]; uint s = RiverSeed[k];
            return Noise(x * f, y * f, z * f, s) + 0.45 * Noise(x * f * 2.3 + 3.1, y * f * 2.3, z * f * 2.3, s ^ 0x55u)
                 + 0.10 * Noise(x * f * 7.1, y * f * 7.1 + 1.7, z * f * 7.1, s ^ 0xa1u) + 0.035 * Noise(x * f * 21.3, y * f * 21.3, z * f * 21.3 + 5.5, s ^ 0x1bu);
        }

        // The river field: zero along the river's middle. dist is how far the point is from it in metres, width the river's width there.
        public static double RiverDist(double x, double y, double z, int k, out double width)
        {
            double f = RiverFreq[k];
            double r = RiverField(x, y, z, k);
            double h = 1.0 / (f * 260.0);
            double a = RiverField(x + h, y, z, k) - r, b = RiverField(x, y + h, z, k) - r, c = RiverField(x, y, z + h, k) - r;
            double g = Math.Sqrt(a * a + b * b + c * c) / (h * R);
            width = RiverWidth[k] * (0.55 + 0.9 * (0.5 + 0.5 * Noise(x * f * 0.6, y * f * 0.6, z * f * 0.6, RiverSeed[k] ^ 0x77u)));
            return Math.Abs(r) / Math.Max(g, 1e-9);
        }

        // is this point in a river (the two big kinds), for placing roads and buildings
        public static bool InRiver(double x, double y, double z)
        {
            for (int k = 0; k < 2; k++)
            {
                double w, d = RiverDist(x, y, z, k, out w);
                if (d < w * 0.5) return true;
            }
            return false;
        }

        public static bool IsWater(double lon, double lat, double lodMetres)
        {
            double x, y, z; Vec(lon, lat, out x, out y, out z);
            double e = Elev(lon, lat, x, y, z, lodMetres);
            if (e <= 0) return true;
            return InRiver(x, y, z);
        }

        // ------------------------------------------------------------------ countries (a warped Voronoi diagram)

        const double CellC = 0.30;

        static void Warp(double x, double y, double z, out double px, out double py, out double pz)
        {
            px = x + 0.030 * Noise(x * 3.3, y * 3.3, z * 3.3, S1 ^ S5) + 0.012 * Noise(x * 11.7, y * 11.7, z * 11.7, S2 ^ S5) + 0.003 * Noise(x * 41, y * 41, z * 41, S3 ^ S5);
            py = y + 0.030 * Noise(x * 3.3 + 5.2, y * 3.3, z * 3.3, S2 ^ S6) + 0.012 * Noise(x * 11.7, y * 11.7 + 2.9, z * 11.7, S3 ^ S6) + 0.003 * Noise(x * 41, y * 41, z * 41 + 8.8, S4 ^ S6);
            pz = z + 0.030 * Noise(x * 3.3, y * 3.3 + 7.7, z * 3.3, S3 ^ S1) + 0.012 * Noise(x * 11.7, y * 11.7, z * 11.7 + 6.1, S4 ^ S1) + 0.003 * Noise(x * 41, y * 41 + 3.3, z * 41, S5 ^ S1);
        }

        static uint CellHash(int x, int y, int z)
        {
            uint h = unchecked((uint)(x * 374761393) ^ (uint)(y * 668265263) ^ (uint)(z * 1274126177) ^ 0x5bd1e995u);
            h = unchecked((h ^ (h >> 15)) * 2246822519u); h ^= h >> 13; h = unchecked(h * 3266489917u); h ^= h >> 16;
            return h;
        }

        // The country a point is in (a number), and how far it is from the nearest border in metres.
        [ThreadStatic] static double[] seedBuf;

        public static int Region(double x, double y, double z, out double borderMetres)
        {
            double px, py, pz; Warp(x, y, z, out px, out py, out pz);
            int cx = (int)Math.Floor(px / CellC), cy = (int)Math.Floor(py / CellC), cz = (int)Math.Floor(pz / CellC);
            if (seedBuf == null) seedBuf = new double[27 * 4];
            double[] sb = seedBuf;
            double d1 = 1e9; int best = 0, bi = 0, n = 0;
            for (int i = cx - 1; i <= cx + 1; i++)
                for (int j = cy - 1; j <= cy + 1; j++)
                    for (int k = cz - 1; k <= cz + 1; k++)
                    {
                        uint h = CellHash(i, j, k);
                        double sx = (i + 0.2 + 0.6 * ((h & 1023) / 1023.0)) * CellC, sy = (j + 0.2 + 0.6 * (((h >> 10) & 1023) / 1023.0)) * CellC, sz = (k + 0.2 + 0.6 * (((h >> 20) & 1023) / 1023.0)) * CellC;
                        double dx = px - sx, dy = py - sy, dz = pz - sz;
                        double d = dx * dx + dy * dy + dz * dz;
                        sb[n * 4] = sx; sb[n * 4 + 1] = sy; sb[n * 4 + 2] = sz; sb[n * 4 + 3] = d;
                        if (d < d1) { d1 = d; bi = n; best = (int)(h & 0x7fffffff); }
                        n++;
                    }
            // the distance to the nearest border: the smallest distance to the plane half way to each other seed
            double md = 1e9, ax = sb[bi * 4], ay = sb[bi * 4 + 1], az = sb[bi * 4 + 2];
            for (int q = 0; q < n; q++)
            {
                if (q == bi) continue;
                double ex = sb[q * 4] - ax, ey = sb[q * 4 + 1] - ay, ez = sb[q * 4 + 2] - az;
                double sepa = Math.Sqrt(ex * ex + ey * ey + ez * ez);
                double dd = (sb[q * 4 + 3] - d1) / (2.0 * Math.Max(sepa, 1e-6));
                if (dd < md) md = dd;
            }
            borderMetres = md * R / 1.3;   // (the warp stretches it a little)
            return best;
        }
    }
}
