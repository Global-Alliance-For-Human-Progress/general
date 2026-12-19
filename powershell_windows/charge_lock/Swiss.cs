// The map data for Charge Lock: Switzerland (border and lakes), its neighbouring countries, the
// charging locations (as longitude / latitude) and the motorway links between them. Hand-simplified,
// so it is a recognisable outline and not a survey.
using System;
using System.Collections.Generic;

namespace Lock
{
    // One charging location: a town or a motorway stop with a handful of charge points.
    class Site
    {
        public string Name, Code;   // Code is the short prefix of its charge point ids, e.g. ZRH-4821
        public int Country;         // index into Swiss.Countries
        public double Lon, Lat;
        public int Count;           // charge points to draw
        public bool Label;          // big enough to carry its name on the map
    }

    // A power station or grid node: nuclear, hydro (or pumped storage) or a substation / border link.
    class Plant
    {
        public string Name;
        public int Kind;            // 0 nuclear, 1 hydro, 2 substation or border link
        public double Lon, Lat;
        public int Mw;              // rated output in MW
        public bool Label;          // carries its name on the map
    }

    // A neighbouring country as a polygon (longitude / latitude) that shares its border with Switzerland.
    class Land
    {
        public string Name;
        public double[][] Pts;
    }

    static class Swiss
    {
        public static readonly string[] Countries = { "CH", "DE", "FR", "IT", "AT", "LI" };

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
            // Lake Biel
            new[] { new[] {7.05, 47.05}, new[] {7.20, 47.11}, new[] {7.17, 47.13}, new[] {7.03, 47.07} },
            // Lake Zurich
            new[] { new[] {8.54, 47.36}, new[] {8.62, 47.30}, new[] {8.75, 47.25}, new[] {8.82, 47.23}, new[] {8.70, 47.23}, new[] {8.60, 47.31} },
            // Lake Lucerne
            new[] { new[] {8.28, 47.05}, new[] {8.38, 47.00}, new[] {8.50, 46.98}, new[] {8.60, 46.97}, new[] {8.47, 47.03}, new[] {8.35, 47.05} },
            // Lake Thun
            new[] { new[] {7.62, 46.76}, new[] {7.76, 46.72}, new[] {7.88, 46.69}, new[] {7.78, 46.70}, new[] {7.65, 46.74} },
            // Lake Maggiore (Swiss part, then the Italian part)
            new[] { new[] {8.72, 46.12}, new[] {8.80, 46.17}, new[] {8.86, 46.12}, new[] {8.78, 46.03}, new[] {8.72, 46.06} },
            new[] { new[] {8.78, 46.03}, new[] {8.72, 45.93}, new[] {8.62, 45.84}, new[] {8.56, 45.76}, new[] {8.52, 45.78}, new[] {8.52, 45.87}, new[] {8.62, 45.96}, new[] {8.72, 46.06} },
            // Lake Lugano
            new[] { new[] {8.90, 46.01}, new[] {9.00, 46.03}, new[] {9.05, 45.94}, new[] {8.95, 45.93} },
            // Lake Como
            new[] { new[] {9.37, 46.15}, new[] {9.30, 46.02}, new[] {9.22, 45.93}, new[] {9.10, 45.82}, new[] {9.06, 45.80}, new[] {9.12, 45.83}, new[] {9.27, 45.96}, new[] {9.34, 46.06}, new[] {9.40, 46.13} },
            // Lake Garda
            new[] { new[] {10.82, 45.90}, new[] {10.78, 45.70}, new[] {10.70, 45.55}, new[] {10.62, 45.48}, new[] {10.58, 45.52}, new[] {10.66, 45.64}, new[] {10.72, 45.80} }
        };

        // Name, short code, country, longitude, latitude, charge points to draw, carries its name on the map.
        // Most important first: a smaller screen only shows the first few that fit.
        static Site S(string name, string code, string country, double lon, double lat, int count, bool label)
        {
            Site s = new Site();
            s.Name = name; s.Code = code; s.Country = Array.IndexOf(Countries, country);
            s.Lon = lon; s.Lat = lat; s.Count = count; s.Label = label;
            return s;
        }

        public static readonly Site[] Sites = {
            // Swiss cities
            S("ZURICH", "ZRH", "CH", 8.54, 47.37, 10, true), S("GENEVA", "GVA", "CH", 6.14, 46.20, 8, true), S("BASEL", "BSL", "CH", 7.59, 47.56, 7, true),
            S("BERN", "BRN", "CH", 7.45, 46.95, 7, true), S("LAUSANNE", "LSN", "CH", 6.63, 46.52, 7, true), S("LUCERNE", "LUZ", "CH", 8.31, 47.05, 5, true),
            S("ST. GALLEN", "SGL", "CH", 9.38, 47.42, 5, true), S("LUGANO", "LUG", "CH", 8.95, 46.00, 5, true), S("WINTERTHUR", "WTH", "CH", 8.72, 47.50, 4, true),
            S("CHUR", "CHR", "CH", 9.53, 46.85, 4, true), S("SION", "SIO", "CH", 7.36, 46.23, 4, true), S("FRIBOURG", "FRI", "CH", 7.15, 46.80, 4, true),
            S("NEUCHATEL", "NEU", "CH", 6.93, 47.00, 4, true), S("BIEL", "BIE", "CH", 7.25, 47.14, 3, true), S("THUN", "THU", "CH", 7.63, 46.76, 3, true),
            S("BELLINZONA", "BLZ", "CH", 9.02, 46.19, 3, true), S("LOCARNO", "LOC", "CH", 8.80, 46.17, 3, true), S("DAVOS", "DAV", "CH", 9.84, 46.80, 3, true),
            S("ST. MORITZ", "STM", "CH", 9.84, 46.49, 3, true), S("ZERMATT", "ZER", "CH", 7.75, 46.02, 2, true), S("MONTREUX", "MTX", "CH", 6.91, 46.43, 3, true),
            S("AARAU", "AAR", "CH", 8.04, 47.39, 3, false), S("BADEN", "BAD", "CH", 8.31, 47.47, 3, false), S("ZUG", "ZUG", "CH", 8.52, 47.17, 3, false),
            S("SCHAFFHAUSEN", "SHA", "CH", 8.63, 47.70, 3, false), S("YVERDON", "YVE", "CH", 6.64, 46.78, 3, false), S("MARTIGNY", "MAR", "CH", 7.07, 46.10, 3, false),
            S("BRIG", "BRG", "CH", 7.99, 46.32, 3, false), S("KLOTEN", "KLO", "CH", 8.56, 47.45, 3, false), S("CHIASSO", "CHI", "CH", 9.02, 45.85, 3, false),
            // Neighbouring cities (roaming partners and cross-border drivers)
            S("MILAN", "MIL", "IT", 9.19, 45.46, 6, true), S("MUNICH", "MUC", "DE", 11.58, 48.14, 4, true), S("LYON", "LYO", "FR", 4.84, 45.76, 4, true),
            S("STUTTGART", "STU", "DE", 9.18, 48.78, 4, true), S("TURIN", "TOR", "IT", 7.69, 45.07, 4, true), S("VERONA", "VRN", "IT", 10.99, 45.44, 4, true),
            S("STRASBOURG", "STR", "FR", 7.75, 48.58, 3, true), S("FREIBURG", "FBG", "DE", 7.85, 47.99, 3, true), S("KONSTANZ", "KON", "DE", 9.18, 47.66, 3, true),
            S("ANNECY", "ANN", "FR", 6.13, 45.90, 3, true), S("CHAMBERY", "CHB", "FR", 5.92, 45.57, 3, true), S("BESANCON", "BSN", "FR", 6.02, 47.24, 3, true),
            S("MULHOUSE", "MUL", "FR", 7.34, 47.75, 3, true), S("GRENOBLE", "GRN", "FR", 5.72, 45.19, 3, true), S("DIJON", "DIJ", "FR", 5.04, 47.32, 2, true),
            S("INNSBRUCK", "INN", "AT", 11.40, 47.27, 3, true), S("BREGENZ", "BRZ", "AT", 9.75, 47.50, 3, true), S("COMO", "COM", "IT", 9.09, 45.81, 3, true),
            S("BERGAMO", "BGY", "IT", 9.67, 45.70, 3, true), S("AOSTA", "AOS", "IT", 7.32, 45.74, 2, true), S("BOLZANO", "BOZ", "IT", 11.35, 46.50, 2, true),
            S("ULM", "ULM", "DE", 9.99, 48.40, 3, true), S("FRIEDRICHSHAFEN", "FRH", "DE", 9.48, 47.65, 3, true), S("BRESCIA", "BRE", "IT", 10.22, 45.54, 3, false),
            // Smaller Swiss towns and motorway stops
            S("LENZBURG", "LEN", "CH", 8.18, 47.39, 2, false), S("OLTEN", "OLT", "CH", 7.91, 47.35, 2, false), S("SOLOTHURN", "SOL", "CH", 7.54, 47.21, 2, false),
            S("BURGDORF", "BUR", "CH", 7.63, 47.06, 2, false), S("LANGENTHAL", "LGT", "CH", 7.79, 47.21, 2, false), S("SURSEE", "SUR", "CH", 8.11, 47.17, 2, false),
            S("KERZERS", "KER", "CH", 7.19, 46.98, 2, false), S("BULLE", "BUL", "CH", 7.06, 46.62, 2, false), S("VEVEY", "VEV", "CH", 6.84, 46.46, 2, false),
            S("MORGES", "MOR", "CH", 6.50, 46.51, 2, false), S("NYON", "NYO", "CH", 6.24, 46.38, 2, false), S("INTERLAKEN", "INT", "CH", 7.86, 46.69, 2, false),
            S("DELEMONT", "DEL", "CH", 7.34, 47.37, 2, false), S("LA CHAUX-DE-FONDS", "LCF", "CH", 6.83, 47.10, 2, false), S("FRAUENFELD", "FRF", "CH", 8.90, 47.56, 2, false),
            S("WIL", "WIL", "CH", 9.05, 47.46, 2, false), S("ROMANSHORN", "ROM", "CH", 9.38, 47.56, 2, false), S("KREUZLINGEN", "KRZ", "CH", 9.17, 47.65, 2, false),
            S("RAPPERSWIL", "RAP", "CH", 8.82, 47.23, 2, false), S("USTER", "UST", "CH", 8.72, 47.35, 2, false), S("GLARUS", "GLA", "CH", 9.07, 47.04, 2, false),
            S("SARGANS", "SAR", "CH", 9.44, 47.05, 2, false), S("SCHWYZ", "SCW", "CH", 8.65, 47.02, 2, false), S("ALTDORF", "ALT", "CH", 8.64, 46.88, 2, false),
            S("ANDERMATT", "AND", "CH", 8.60, 46.64, 2, false), S("AIROLO", "AIR", "CH", 8.61, 46.53, 2, false), S("BIASCA", "BIA", "CH", 8.97, 46.36, 2, false),
            S("VISP", "VIS", "CH", 7.88, 46.29, 2, false), S("CRANS-MONTANA", "CRM", "CH", 7.48, 46.31, 2, false), S("VERBIER", "VER", "CH", 7.23, 46.10, 2, false),
            S("GSTAAD", "GST", "CH", 7.29, 46.47, 2, false), S("SAAS-FEE", "SAA", "CH", 7.93, 46.11, 1, false), S("ENGELBERG", "ENG", "CH", 8.40, 46.82, 1, false),
            S("SAN BERNARDINO", "SBE", "CH", 9.18, 46.46, 1, false), S("THUSIS", "THS", "CH", 9.44, 46.70, 1, false), S("FLIMS", "FLI", "CH", 9.28, 46.84, 1, false),
            S("DISENTIS", "DIS", "CH", 8.85, 46.70, 1, false), S("SCUOL", "SCU", "CH", 10.30, 46.80, 1, false), S("APPENZELL", "APP", "CH", 9.41, 47.33, 1, false),
            S("EINSIEDELN", "EIN", "CH", 8.75, 47.13, 1, false),
            // Smaller neighbouring towns
            S("ANNEMASSE", "ANE", "FR", 6.24, 46.19, 2, false), S("THONON", "THO", "FR", 6.48, 46.35, 2, false), S("PONTARLIER", "PON", "FR", 6.35, 46.90, 2, false),
            S("BELFORT", "BLF", "FR", 6.86, 47.64, 2, false), S("COLMAR", "COL", "FR", 7.36, 48.08, 2, false), S("CHAMONIX", "CHX", "FR", 6.87, 45.92, 2, false),
            S("OFFENBURG", "OFF", "DE", 7.94, 48.47, 2, false), S("DONAUESCHINGEN", "DON", "DE", 8.50, 47.95, 2, false), S("RAVENSBURG", "RAV", "DE", 9.61, 47.78, 2, false),
            S("MEMMINGEN", "MEM", "DE", 10.18, 47.98, 2, false), S("KEMPTEN", "KEM", "DE", 10.31, 47.73, 2, false),
            S("FELDKIRCH", "FEL", "AT", 9.60, 47.24, 2, false), S("BLUDENZ", "BDZ", "AT", 9.82, 47.15, 1, false), S("LANDECK", "LDK", "AT", 10.57, 47.14, 1, false),
            S("VADUZ", "VDZ", "LI", 9.52, 47.14, 2, false),
            S("VARESE", "VAR", "IT", 8.83, 45.82, 2, false), S("DOMODOSSOLA", "DOM", "IT", 8.29, 46.12, 2, false), S("SONDRIO", "SON", "IT", 9.87, 46.17, 2, false)
        };

        static Plant PL(string name, int kind, double lon, double lat, int mw, bool label = true)
        {
            Plant p = new Plant();
            p.Name = name; p.Kind = kind; p.Lon = lon; p.Lat = lat; p.Mw = mw; p.Label = label;
            return p;
        }

        // Swiss power stations and grid nodes at their real places, with their rated output.
        public static readonly Plant[] Plants = {
            PL("LEIBSTADT", 0, 8.18, 47.60, 1220), PL("BEZNAU", 0, 8.23, 47.55, 740, false), PL("GOESGEN", 0, 7.97, 47.37, 1010),
            PL("GRANDE DIXENCE", 1, 7.40, 46.08, 2000), PL("NANT DE DRANCE", 1, 6.97, 46.07, 900), PL("LINTH-LIMMERN", 1, 8.99, 46.81, 1450),
            PL("GRIMSEL", 1, 8.33, 46.56, 1100), PL("ROBIEI", 1, 8.52, 46.45, 390), PL("VERZASCA", 1, 8.85, 46.26, 105), PL("SILS", 1, 9.43, 46.70, 460),
            PL("LAUFENBURG", 2, 8.06, 47.56, 3000), PL("BASSECOURT", 2, 7.24, 47.34, 2400), PL("CAMPOCOLOGNO", 2, 10.13, 46.24, 1800)
        };

        // Motorway and main road links between locations (only drawn when both are on the map).
        public static readonly string[][] Roads = {
            // A1 and the Mittelland
            new[] {"GENEVA", "NYON"}, new[] {"NYON", "MORGES"}, new[] {"MORGES", "LAUSANNE"}, new[] {"LAUSANNE", "FRIBOURG"}, new[] {"FRIBOURG", "BERN"},
            new[] {"LAUSANNE", "YVERDON"}, new[] {"YVERDON", "NEUCHATEL"}, new[] {"NEUCHATEL", "BIEL"}, new[] {"BIEL", "BERN"}, new[] {"BIEL", "SOLOTHURN"},
            new[] {"SOLOTHURN", "OLTEN"}, new[] {"BERN", "BURGDORF"}, new[] {"BURGDORF", "LANGENTHAL"}, new[] {"LANGENTHAL", "OLTEN"}, new[] {"BERN", "KERZERS"},
            new[] {"OLTEN", "AARAU"}, new[] {"AARAU", "LENZBURG"}, new[] {"LENZBURG", "ZURICH"}, new[] {"BADEN", "ZURICH"}, new[] {"ZURICH", "KLOTEN"},
            new[] {"KLOTEN", "WINTERTHUR"}, new[] {"WINTERTHUR", "FRAUENFELD"}, new[] {"FRAUENFELD", "WIL"}, new[] {"WIL", "ST. GALLEN"}, new[] {"ST. GALLEN", "ROMANSHORN"},
            new[] {"WINTERTHUR", "SCHAFFHAUSEN"}, new[] {"FRAUENFELD", "KREUZLINGEN"}, new[] {"ST. GALLEN", "APPENZELL"},
            // A2 over the Gotthard, A13 over San Bernardino, A3 and A9
            new[] {"BASEL", "OLTEN"}, new[] {"BASEL", "BADEN"}, new[] {"OLTEN", "SURSEE"}, new[] {"SURSEE", "LUCERNE"}, new[] {"LUCERNE", "ALTDORF"},
            new[] {"ALTDORF", "ANDERMATT"}, new[] {"ALTDORF", "AIROLO"}, new[] {"AIROLO", "BIASCA"}, new[] {"BIASCA", "BELLINZONA"}, new[] {"BELLINZONA", "LUGANO"},
            new[] {"LUGANO", "CHIASSO"}, new[] {"BELLINZONA", "LOCARNO"}, new[] {"BELLINZONA", "SAN BERNARDINO"}, new[] {"SAN BERNARDINO", "THUSIS"}, new[] {"THUSIS", "CHUR"},
            new[] {"CHUR", "SARGANS"}, new[] {"CHUR", "DAVOS"}, new[] {"DAVOS", "ST. MORITZ"}, new[] {"ZURICH", "ZUG"}, new[] {"ZUG", "LUCERNE"}, new[] {"ZUG", "SCHWYZ"},
            new[] {"ZURICH", "RAPPERSWIL"}, new[] {"RAPPERSWIL", "SARGANS"}, new[] {"ZURICH", "USTER"}, new[] {"RAPPERSWIL", "EINSIEDELN"}, new[] {"SARGANS", "GLARUS"},
            new[] {"LAUSANNE", "VEVEY"}, new[] {"VEVEY", "MONTREUX"}, new[] {"MONTREUX", "MARTIGNY"}, new[] {"MARTIGNY", "SION"}, new[] {"SION", "VISP"},
            new[] {"VISP", "BRIG"}, new[] {"VISP", "ZERMATT"}, new[] {"VISP", "SAAS-FEE"}, new[] {"SION", "CRANS-MONTANA"}, new[] {"MARTIGNY", "VERBIER"},
            new[] {"BERN", "THUN"}, new[] {"THUN", "INTERLAKEN"}, new[] {"THUN", "GSTAAD"}, new[] {"FRIBOURG", "BULLE"}, new[] {"BASEL", "DELEMONT"}, new[] {"DELEMONT", "BIEL"},
            new[] {"NEUCHATEL", "LA CHAUX-DE-FONDS"}, new[] {"ALTDORF", "ENGELBERG"}, new[] {"CHUR", "FLIMS"}, new[] {"ANDERMATT", "DISENTIS"}, new[] {"DAVOS", "SCUOL"},
            // Across the borders
            new[] {"GENEVA", "ANNEMASSE"}, new[] {"ANNEMASSE", "ANNECY"}, new[] {"ANNECY", "CHAMBERY"}, new[] {"CHAMBERY", "GRENOBLE"}, new[] {"ANNEMASSE", "THONON"},
            new[] {"ANNEMASSE", "CHAMONIX"}, new[] {"MARTIGNY", "CHAMONIX"}, new[] {"GENEVA", "LYON"}, new[] {"ANNECY", "LYON"},
            new[] {"YVERDON", "PONTARLIER"}, new[] {"PONTARLIER", "BESANCON"}, new[] {"BESANCON", "DIJON"}, new[] {"BASEL", "MULHOUSE"}, new[] {"MULHOUSE", "COLMAR"},
            new[] {"COLMAR", "STRASBOURG"}, new[] {"MULHOUSE", "BELFORT"}, new[] {"BELFORT", "BESANCON"}, new[] {"BASEL", "FREIBURG"}, new[] {"FREIBURG", "OFFENBURG"},
            new[] {"OFFENBURG", "STRASBOURG"}, new[] {"OFFENBURG", "STUTTGART"}, new[] {"FREIBURG", "DONAUESCHINGEN"}, new[] {"DONAUESCHINGEN", "SCHAFFHAUSEN"}, new[] {"SCHAFFHAUSEN", "KONSTANZ"},
            new[] {"KREUZLINGEN", "KONSTANZ"}, new[] {"KONSTANZ", "FRIEDRICHSHAFEN"}, new[] {"FRIEDRICHSHAFEN", "RAVENSBURG"}, new[] {"RAVENSBURG", "ULM"}, new[] {"ULM", "STUTTGART"},
            new[] {"ULM", "MUNICH"}, new[] {"RAVENSBURG", "MEMMINGEN"}, new[] {"MEMMINGEN", "MUNICH"}, new[] {"MEMMINGEN", "KEMPTEN"}, new[] {"KEMPTEN", "BREGENZ"},
            new[] {"ST. GALLEN", "BREGENZ"}, new[] {"SARGANS", "VADUZ"}, new[] {"VADUZ", "FELDKIRCH"}, new[] {"FELDKIRCH", "BREGENZ"}, new[] {"FELDKIRCH", "BLUDENZ"},
            new[] {"BLUDENZ", "LANDECK"}, new[] {"LANDECK", "INNSBRUCK"}, new[] {"SCUOL", "LANDECK"}, new[] {"INNSBRUCK", "MUNICH"}, new[] {"INNSBRUCK", "BOLZANO"},
            new[] {"CHIASSO", "COMO"}, new[] {"COMO", "MILAN"}, new[] {"MILAN", "VARESE"}, new[] {"LUGANO", "VARESE"}, new[] {"MILAN", "BERGAMO"}, new[] {"BERGAMO", "BRESCIA"},
            new[] {"BRESCIA", "VERONA"}, new[] {"MILAN", "TURIN"}, new[] {"BRIG", "DOMODOSSOLA"}, new[] {"DOMODOSSOLA", "MILAN"}, new[] {"MARTIGNY", "AOSTA"}, new[] {"AOSTA", "TURIN"},
            new[] {"COMO", "SONDRIO"}, new[] {"SONDRIO", "ST. MORITZ"}, new[] {"SONDRIO", "BOLZANO"}, new[] {"BOLZANO", "VERONA"}, new[] {"CHAMBERY", "TURIN"}
        };

        // The names of Swiss locations (for load balancing and site lines) and every location's code (for charge point ids).
        public static readonly string[] SwissNames = SwissOnly(true);
        public static readonly string[] Codes = SwissOnly(false);

        static string[] SwissOnly(bool names)
        {
            List<string> l = new List<string>();
            foreach (Site s in Sites) if (s.Country == 0) l.Add(names ? s.Name : s.Code);
            return l.ToArray();
        }

        // Country labels: text and the position it is drawn at.
        public static readonly object[][] CountryLabels = {
            new object[] {"FRANCE", 5.2, 47.6}, new object[] {"GERMANY", 9.9, 48.35}, new object[] {"AUSTRIA", 11.0, 47.2},
            new object[] {"ITALY", 9.9, 45.2}, new object[] {"SWITZERLAND", 8.05, 46.52}
        };

        static void Chain(List<double[]> l, int from, int to) { for (int i = from; i <= to; i++) l.Add(Outline[i]); }
        static void Pts(List<double[]> l, params double[][] pts) { l.AddRange(pts); }
        static double[] P(double lon, double lat) { return new[] { lon, lat }; }

        // France, Germany, Austria, Italy and Liechtenstein. Each polygon shares its border vertices with the
        // Swiss outline, so the countries fit together without gaps; the far edges run off the screen.
        public static Land[] Neighbours()
        {
            List<double[]> fr = new List<double[]>(), de = new List<double[]>(), at = new List<double[]>(), it = new List<double[]>();
            Chain(fr, 80, 92); Chain(fr, 0, 16);
            Pts(fr, P(7.58, 47.75), P(7.58, 47.95), P(7.72, 48.25), P(7.84, 48.55), P(8.15, 48.97), P(8.20, 49.50), P(2.0, 49.50), P(2.0, 43.0),
                P(7.50, 43.0), P(7.50, 43.80), P(7.20, 44.15), P(6.95, 44.50), P(6.75, 44.90), P(6.90, 45.25), P(6.80, 45.45), P(6.88, 45.68), P(6.87, 45.83));
            Chain(de, 16, 33);
            Pts(de, P(9.75, 47.54), P(10.10, 47.57), P(10.45, 47.55), P(10.90, 47.50), P(11.30, 47.45), P(11.65, 47.62), P(13.5, 47.62), P(13.5, 50.5),
                P(8.20, 50.5), P(8.15, 48.97), P(7.84, 48.55), P(7.72, 48.25), P(7.58, 47.95), P(7.58, 47.75));
            Chain(at, 33, 44);
            Pts(at, P(10.70, 46.86), P(11.10, 46.88), P(11.50, 47.00), P(13.5, 47.00), P(13.5, 47.62), P(11.65, 47.62), P(11.30, 47.45), P(10.90, 47.50),
                P(10.45, 47.55), P(10.10, 47.57), P(9.75, 47.54));
            Chain(it, 45, 80);
            Pts(it, P(6.87, 45.83), P(6.88, 45.68), P(6.80, 45.45), P(6.90, 45.25), P(6.75, 44.90), P(6.95, 44.50), P(7.20, 44.15), P(7.50, 43.80),
                P(7.50, 43.0), P(12.50, 43.0), P(12.45, 44.90), P(12.30, 45.45), P(12.55, 45.55), P(13.5, 45.65), P(13.5, 47.00), P(11.50, 47.00),
                P(11.10, 46.88), P(10.70, 46.86), Outline[44]);
            Land[] lands = new Land[5];
            lands[0] = new Land { Name = "FRANCE", Pts = fr.ToArray() };
            lands[1] = new Land { Name = "GERMANY", Pts = de.ToArray() };
            lands[2] = new Land { Name = "AUSTRIA", Pts = at.ToArray() };
            lands[3] = new Land { Name = "ITALY", Pts = it.ToArray() };
            lands[4] = new Land { Name = "LIECHTENSTEIN", Pts = new[] { Outline[35], P(9.63, 47.26), P(9.62, 47.12), Outline[38], Outline[37], Outline[36] } };
            return lands;
        }
    }
}
