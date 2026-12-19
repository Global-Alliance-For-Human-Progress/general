// A simplified map of Switzerland for Charge Lock: the border, the main lakes, the biggest cities
// (as longitude / latitude) and the motorway links between them. Hand-simplified, so it is a
// recognisable outline and not a survey.
using System;

namespace Lock
{
    static class Swiss
    {
        public const double MinLon = 5.95, MaxLon = 10.55, MinLat = 45.75, MaxLat = 47.85;

        // Border, clockwise from the western tip near Geneva (lon, lat).
        public static readonly double[][] Outline = {
            new[] {5.96, 46.15}, new[] {6.00, 46.24}, new[] {6.10, 46.30}, new[] {6.17, 46.37}, new[] {6.17, 46.46},
            new[] {6.25, 46.62}, new[] {6.38, 46.73}, new[] {6.47, 46.91}, new[] {6.72, 47.07}, new[] {6.88, 47.16},
            new[] {6.98, 47.23}, new[] {7.05, 47.36}, new[] {6.99, 47.49}, new[] {7.20, 47.50}, new[] {7.45, 47.47},
            new[] {7.55, 47.57}, new[] {7.65, 47.60}, new[] {7.82, 47.57}, new[] {8.08, 47.57}, new[] {8.25, 47.62},
            new[] {8.43, 47.57}, new[] {8.52, 47.58}, new[] {8.57, 47.62}, new[] {8.46, 47.70}, new[] {8.55, 47.79},
            new[] {8.62, 47.81}, new[] {8.72, 47.74}, new[] {8.87, 47.70}, new[] {8.88, 47.65}, new[] {9.05, 47.67},
            new[] {9.17, 47.66}, new[] {9.37, 47.56}, new[] {9.49, 47.48}, new[] {9.62, 47.51}, new[] {9.63, 47.45},
            new[] {9.55, 47.30}, new[] {9.47, 47.17}, new[] {9.50, 47.06}, new[] {9.62, 47.04}, new[] {9.72, 47.07},
            new[] {9.88, 46.95}, new[] {10.08, 46.87}, new[] {10.25, 46.87}, new[] {10.37, 46.96}, new[] {10.47, 46.88},
            new[] {10.49, 46.62}, new[] {10.40, 46.54}, new[] {10.25, 46.62}, new[] {10.14, 46.62}, new[] {10.12, 46.45},
            new[] {10.08, 46.30}, new[] {10.12, 46.23}, new[] {9.96, 46.31}, new[] {9.80, 46.30}, new[] {9.66, 46.30},
            new[] {9.51, 46.33}, new[] {9.38, 46.44}, new[] {9.28, 46.30}, new[] {9.18, 46.20}, new[] {9.17, 46.00},
            new[] {9.12, 45.90}, new[] {9.03, 45.83}, new[] {8.92, 45.84}, new[] {8.90, 45.95}, new[] {8.85, 45.98},
            new[] {8.80, 46.05}, new[] {8.72, 46.12}, new[] {8.55, 46.18}, new[] {8.47, 46.30}, new[] {8.38, 46.42},
            new[] {8.30, 46.44}, new[] {8.15, 46.30}, new[] {8.04, 46.25}, new[] {8.13, 46.17}, new[] {7.99, 46.05},
            new[] {7.87, 45.94}, new[] {7.70, 45.92}, new[] {7.60, 45.99}, new[] {7.40, 45.97}, new[] {7.17, 45.87},
            new[] {7.07, 45.93}, new[] {6.98, 46.02}, new[] {6.95, 46.08}, new[] {6.88, 46.20}, new[] {6.80, 46.39},
            new[] {6.62, 46.44}, new[] {6.45, 46.39}, new[] {6.30, 46.34}, new[] {6.24, 46.30}, new[] {6.28, 46.24},
            new[] {6.27, 46.17}, new[] {6.20, 46.12}, new[] {6.08, 46.12}
        };

        public static readonly double[][][] Lakes = {
            // Lake Geneva
            new[] { new[] {6.15, 46.21}, new[] {6.24, 46.30}, new[] {6.35, 46.37}, new[] {6.48, 46.45}, new[] {6.63, 46.50}, new[] {6.83, 46.45}, new[] {6.93, 46.40}, new[] {6.82, 46.39}, new[] {6.62, 46.43}, new[] {6.45, 46.39}, new[] {6.30, 46.34}, new[] {6.22, 46.28} },
            // Lake Constance
            new[] { new[] {9.17, 47.66}, new[] {9.30, 47.64}, new[] {9.45, 47.60}, new[] {9.62, 47.52}, new[] {9.70, 47.55}, new[] {9.62, 47.60}, new[] {9.45, 47.65}, new[] {9.25, 47.70} },
            // Lake Neuchatel
            new[] { new[] {6.82, 46.83}, new[] {6.95, 47.00}, new[] {7.05, 47.00}, new[] {6.98, 46.90}, new[] {6.92, 46.82} },
            // Lake Zurich
            new[] { new[] {8.54, 47.36}, new[] {8.62, 47.30}, new[] {8.75, 47.25}, new[] {8.82, 47.23}, new[] {8.70, 47.23}, new[] {8.60, 47.31} },
            // Lake Lucerne
            new[] { new[] {8.28, 47.05}, new[] {8.38, 47.00}, new[] {8.50, 46.98}, new[] {8.60, 46.97}, new[] {8.47, 47.03}, new[] {8.35, 47.05} },
            // Lake Maggiore (Swiss part)
            new[] { new[] {8.72, 46.12}, new[] {8.80, 46.17}, new[] {8.86, 46.12}, new[] {8.78, 46.03}, new[] {8.72, 46.06} },
            // Lake Lugano
            new[] { new[] {8.90, 46.01}, new[] {9.00, 46.03}, new[] {9.05, 45.94}, new[] {8.95, 45.93} }
        };

        // name, longitude, latitude, charge points to draw on the big map. Most important first.
        public static readonly object[][] Cities = {
            new object[] {"ZURICH", 8.54, 47.37, 9}, new object[] {"GENEVA", 6.14, 46.20, 7}, new object[] {"BASEL", 7.59, 47.56, 6},
            new object[] {"BERN", 7.45, 46.95, 6}, new object[] {"LAUSANNE", 6.63, 46.52, 6}, new object[] {"LUCERNE", 8.31, 47.05, 4},
            new object[] {"ST. GALLEN", 9.38, 47.42, 4}, new object[] {"LUGANO", 8.95, 46.00, 4}, new object[] {"WINTERTHUR", 8.72, 47.50, 3},
            new object[] {"CHUR", 9.53, 46.85, 3}, new object[] {"SION", 7.36, 46.23, 3}, new object[] {"FRIBOURG", 7.15, 46.80, 3},
            new object[] {"NEUCHATEL", 6.93, 47.00, 3}, new object[] {"BELLINZONA", 9.02, 46.19, 2}, new object[] {"THUN", 7.63, 46.76, 2},
            new object[] {"DAVOS", 9.84, 46.80, 2}, new object[] {"LOCARNO", 8.80, 46.17, 2}, new object[] {"ZERMATT", 7.75, 46.02, 2}
        };

        // Motorway links between cities (only drawn when both are on the map).
        public static readonly string[][] Roads = {
            new[] {"GENEVA", "LAUSANNE"}, new[] {"LAUSANNE", "FRIBOURG"}, new[] {"FRIBOURG", "BERN"}, new[] {"BERN", "ZURICH"},
            new[] {"BASEL", "LUCERNE"}, new[] {"BASEL", "BERN"}, new[] {"ZURICH", "LUCERNE"}, new[] {"LUCERNE", "BELLINZONA"},
            new[] {"BELLINZONA", "LUGANO"}, new[] {"BELLINZONA", "LOCARNO"}, new[] {"ZURICH", "WINTERTHUR"}, new[] {"WINTERTHUR", "ST. GALLEN"},
            new[] {"ZURICH", "CHUR"}, new[] {"CHUR", "DAVOS"}, new[] {"LAUSANNE", "SION"}, new[] {"LAUSANNE", "NEUCHATEL"},
            new[] {"NEUCHATEL", "BERN"}, new[] {"BERN", "THUN"}, new[] {"SION", "ZERMATT"}
        };
    }
}
