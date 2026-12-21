// The city map data: buildings, streets, water, green areas and places, as metres east (x) and north (y) of the
// middle of the city. Every city is made up by CityGen.cs on the world's own terrain, so the street map is
// the same land as the world map around it.
using System;
using System.Collections.Generic;

namespace HackerLock
{
    // One building, street, railway, lake or green area.
    class Poly
    {
        public float[] X, Y;
        public int Kind;          // buildings: 0 home 1 business 2 industrial 3 outbuilding; roads: 0 motorway .. 6 footpath
        public string Name = "";
        public float MinX = 1e9f, MinY = 1e9f, MaxX = -1e9f, MaxY = -1e9f, Cx, Cy;

        public void Finish()
        {
            float sx = 0f, sy = 0f;
            for (int i = 0; i < X.Length; i++)
            {
                if (X[i] < MinX) MinX = X[i]; if (X[i] > MaxX) MaxX = X[i];
                if (Y[i] < MinY) MinY = Y[i]; if (Y[i] > MaxY) MaxY = Y[i];
                sx += X[i]; sy += Y[i];
            }
            Cx = sx / X.Length; Cy = sy / Y.Length;
        }
    }

    class Place
    {
        public string Name;
        public int Kind;   // 0 city 1 district 2 suburb 3 smaller
        public float X, Y;
    }

    class City
    {
        public string Name = "";
        public WCity Wc;
        public double Lat0, Lon0;
        public double Mx0, My0, CosL0;      // the middle of the city in Mercator metres, and the scale from local metres to Mercator metres
        public float HalfW = 7000f, HalfH = 4375f;
        public readonly List<Poly> Buildings = new List<Poly>(), Roads = new List<Poly>(), Rails = new List<Poly>(),
                                   Water = new List<Poly>(), Green = new List<Poly>();
        public readonly List<Place> Places = new List<Place>();
        public readonly List<float[]> Cams = new List<float[]>();

        public City(WCity wc)
        {
            Wc = wc; Name = wc.Name; Lat0 = wc.Lat; Lon0 = wc.Lon;
            Mx0 = Merc.XD(Lon0); My0 = Merc.YD(Lat0); CosL0 = Math.Cos(Lat0 * Math.PI / 180.0);
            HalfW = HalfH = wc.Ru;
        }

        // local metres to Mercator metres and back (the same mapping the world map uses)
        public double MercX(double x) { return Mx0 + x / CosL0; }
        public double MercY(double y) { return My0 + y / CosL0; }
        public double LocalX(double mx) { return (mx - Mx0) * CosL0; }
        public double LocalY(double my) { return (my - My0) * CosL0; }

        public double Lat(float y) { return Merc.LatD(My0 + y / CosL0); }
        public double Lon(float x) { return Merc.LonD(Mx0 + x / CosL0); }

        // the name of the nearest place, for "near Cosmeda"
        public string NearestPlace(float x, float y)
        {
            string best = Name.ToUpperInvariant();
            float bd = float.MaxValue;
            foreach (Place p in Places)
            {
                if (p.Kind > 2) continue;
                float d = (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y);
                if (d < bd) { bd = d; best = p.Name.ToUpperInvariant(); }
            }
            return best;
        }
    }
}
