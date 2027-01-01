// C# port of material-foundation/material-color-utilities (Java), the color engine
// behind Material You: HCT (CAM16 hue/chroma + L* tone) tonal palettes, the sRGB
// solver, and the contrast math. Apache 2.0, (c) Google LLC. Only the pieces the
// DynamicScheme role resolution needs are ported (TONAL_SPOT / PHONE / level 0).

namespace DesktopSpark.App;

/// <summary>Port of utils.MathUtils.</summary>
internal static class McuMath
{
    public static int Signum(double n) => n switch { > 0 => 1, < 0 => -1, _ => 0 };

    public static double Lerp(double start, double stop, double amount) =>
        (1.0 - amount) * start + amount * stop;

    public static double ClampDouble(double min, double max, double value) =>
        Math.Min(Math.Max(value, min), max);

    public static int ClampInt(int min, int max, int value) => Math.Min(Math.Max(value, min), max);

    public static double SanitizeDegreesDouble(double degrees)
    {
        double d = degrees % 360.0;
        return d < 0 ? d + 360.0 : d;
    }

    /// <summary>Port of MathUtils.matrixMultiply: 1x3 row vector times 3x3 matrix.</summary>
    public static double[] MatrixMultiply(double[] row, double[][] matrix) =>
    [
        row[0] * matrix[0][0] + row[1] * matrix[0][1] + row[2] * matrix[0][2],
        row[0] * matrix[1][0] + row[1] * matrix[1][1] + row[2] * matrix[1][2],
        row[0] * matrix[2][0] + row[1] * matrix[2][1] + row[2] * matrix[2][2],
    ];
}

/// <summary>Port of utils.ColorUtils.</summary>
internal static class McuColorUtils
{
    public static readonly double[] WhitePointD65 = [95.047, 100.0, 108.883];

    public static int ArgbFromRgb(int r, int g, int b) =>
        (255 << 24) | ((r & 255) << 16) | ((g & 255) << 8) | (b & 255);

    public static int ArgbFromLinrgb(double[] linrgb) =>
        ArgbFromRgb(Delinearized(linrgb[0]), Delinearized(linrgb[1]), Delinearized(linrgb[2]));

    public static int ArgbFromXyz(double x, double y, double z)
    {
        double[][] m =
        [
            [3.2413774792388685, -1.5376652402851851, -0.49885366846268053],
            [-0.9691452513005321, 1.8758853451067872, 0.04156585616912061],
            [0.05562093689691305, -0.20395524564742123, 1.0571799111220335],
        ];
        return ArgbFromLinrgb(McuMath.MatrixMultiply([x, y, z], m));
    }

    public static double Linearized(int rgbComponent)
    {
        double normalized = rgbComponent / 255.0;
        return normalized <= 0.040449936
            ? normalized / 12.92 * 100.0
            : Math.Pow((normalized + 0.055) / 1.055, 2.4) * 100.0;
    }

    public static int Delinearized(double rgbComponent)
    {
        double normalized = rgbComponent / 100.0;
        double dl = normalized <= 0.0031308
            ? normalized * 12.92
            : 1.055 * Math.Pow(normalized, 1.0 / 2.4) - 0.055;
        return McuMath.ClampInt(0, 255, (int)Math.Round(dl * 255.0));
    }

    public static double YFromLstar(double lstar) => 100.0 * LabInvf((lstar + 16.0) / 116.0);

    public static double LstarFromY(double y) => LabF(y / 100.0) * 116.0 - 16.0;

    public static int ArgbFromLstar(double lstar)
    {
        int component = Delinearized(YFromLstar(lstar));
        return ArgbFromRgb(component, component, component);
    }

    public static double LstarFromArgb(int argb) => LstarFromY(XyzFromArgb(argb)[1]);

    public static double[] XyzFromArgb(int argb)
    {
        double r = Linearized((argb >> 16) & 255);
        double g = Linearized((argb >> 8) & 255);
        double b = Linearized(argb & 255);
        double[][] srgbToXyz =
        [
            [0.41233895, 0.35762064, 0.18051042],
            [0.2126, 0.7152, 0.0722],
            [0.01932141, 0.11916382, 0.95034478],
        ];
        return McuMath.MatrixMultiply([r, g, b], srgbToXyz);
    }

    private static double LabF(double t)
    {
        double e = 216.0 / 24389.0;
        double kappa = 24389.0 / 27.0;
        return t > e ? Math.Pow(t, 1.0 / 3.0) : (kappa * t + 16) / 116;
    }

    private static double LabInvf(double ft)
    {
        double e = 216.0 / 24389.0;
        double kappa = 24389.0 / 27.0;
        double ft3 = ft * ft * ft;
        return ft3 > e ? ft3 : (116 * ft - 16) / kappa;
    }
}

/// <summary>Port of hct.ViewingConditions (sRGB-like default, background L* 50).</summary>
internal sealed class McuViewingConditions
{
    public static readonly McuViewingConditions Default = DefaultWithBackgroundLstar(50.0);

    private readonly double _aw;
    private readonly double _nbb;
    private readonly double _ncb;
    private readonly double _c;
    private readonly double _nc;
    private readonly double _n;
    private readonly double[] _rgbD;
    private readonly double _fl;
    private readonly double _flRoot;
    private readonly double _z;

    public double Aw => _aw;
    public double N => _n;
    public double Nbb => _nbb;
    public double Ncb => _ncb;
    public double C => _c;
    public double Nc => _nc;
    public double[] RgbD => _rgbD;
    public double Fl => _fl;
    public double FlRoot => _flRoot;
    public double Z => _z;

    public static McuViewingConditions DefaultWithBackgroundLstar(double lstar) =>
        Make(McuColorUtils.WhitePointD65, 200.0 / Math.PI * McuColorUtils.YFromLstar(50.0) / 100.0,
            lstar, 2.0, false);

    public static McuViewingConditions Make(
        double[] whitePoint, double adaptingLuminance, double backgroundLstar,
        double surround, bool discountingIlluminant)
    {
        backgroundLstar = Math.Max(0.1, backgroundLstar);
        double[][] matrix = McuCam16.XyzToCam16Rgb;
        double[] xyz = whitePoint;
        double rW = xyz[0] * matrix[0][0] + xyz[1] * matrix[0][1] + xyz[2] * matrix[0][2];
        double gW = xyz[0] * matrix[1][0] + xyz[1] * matrix[1][1] + xyz[2] * matrix[1][2];
        double bW = xyz[0] * matrix[2][0] + xyz[1] * matrix[2][1] + xyz[2] * matrix[2][2];
        double f = 0.8 + surround / 10.0;
        double c = f >= 0.9
            ? McuMath.Lerp(0.59, 0.69, (f - 0.9) * 10.0)
            : McuMath.Lerp(0.525, 0.59, (f - 0.8) * 10.0);
        double d = discountingIlluminant
            ? 1.0
            : f * (1.0 - 1.0 / 3.6 * Math.Exp((-adaptingLuminance - 42.0) / 92.0));
        d = McuMath.ClampDouble(0.0, 1.0, d);
        double nc = f;
        double[] rgbD =
        [
            d * 100.0 / rW + 1.0 - d, d * 100.0 / gW + 1.0 - d, d * 100.0 / bW + 1.0 - d,
        ];
        double k = 1.0 / (5.0 * adaptingLuminance + 1.0);
        double k4 = k * k * k * k;
        double k4F = 1.0 - k4;
        double fl = k4 * adaptingLuminance + 0.1 * k4F * k4F * Math.Cbrt(5.0 * adaptingLuminance);
        double n = McuColorUtils.YFromLstar(backgroundLstar) / whitePoint[1];
        double z = 1.48 + Math.Sqrt(n);
        double nbb = 0.725 / Math.Pow(n, 0.2);
        double ncb = nbb;
        double[] rgbAFactors =
        [
            Math.Pow(fl * rgbD[0] * rW / 100.0, 0.42),
            Math.Pow(fl * rgbD[1] * gW / 100.0, 0.42),
            Math.Pow(fl * rgbD[2] * bW / 100.0, 0.42),
        ];
        double[] rgbA =
        [
            400.0 * rgbAFactors[0] / (rgbAFactors[0] + 27.13),
            400.0 * rgbAFactors[1] / (rgbAFactors[1] + 27.13),
            400.0 * rgbAFactors[2] / (rgbAFactors[2] + 27.13),
        ];
        double aw = (2.0 * rgbA[0] + rgbA[1] + 0.05 * rgbA[2]) * nbb;
        return new McuViewingConditions(n, aw, nbb, ncb, c, nc, rgbD, fl, Math.Pow(fl, 0.25), z);
    }

    private McuViewingConditions(
        double n, double aw, double nbb, double ncb, double c, double nc,
        double[] rgbD, double fl, double flRoot, double z)
    {
        _n = n; _aw = aw; _nbb = nbb; _ncb = ncb; _c = c; _nc = nc;
        _rgbD = rgbD; _fl = fl; _flRoot = flRoot; _z = z;
    }
}

/// <summary>Port of hct.Cam16 (CAM16 color appearance model).</summary>
internal sealed class McuCam16
{
    public static readonly double[][] XyzToCam16Rgb =
    [
        [0.401288, 0.650173, -0.051461],
        [-0.250268, 1.204414, 0.045854],
        [-0.002079, 0.048952, 0.953127],
    ];

    public static readonly double[][] Cam16RgbToXyz =
    [
        [1.8620678, -1.0112547, 0.14918678],
        [0.38752654, 0.62144744, -0.00897398],
        [-0.01584150, -0.03412294, 1.0499644],
    ];

    private readonly double _hue;
    private readonly double _chroma;
    private readonly double _j;

    public double Hue => _hue;
    public double Chroma => _chroma;
    public double J => _j;

    public static McuCam16 FromInt(int argb) =>
        FromIntInViewingConditions(argb, McuViewingConditions.Default);

    public static McuCam16 FromIntInViewingConditions(int argb, McuViewingConditions vc)
    {
        double redL = McuColorUtils.Linearized((argb >> 16) & 255);
        double greenL = McuColorUtils.Linearized((argb >> 8) & 255);
        double blueL = McuColorUtils.Linearized(argb & 255);
        double x = 0.41233895 * redL + 0.35762064 * greenL + 0.18051042 * blueL;
        double y = 0.2126 * redL + 0.7152 * greenL + 0.0722 * blueL;
        double z = 0.01932141 * redL + 0.11916382 * greenL + 0.95034478 * blueL;
        return FromXyzInViewingConditions(x, y, z, vc);
    }

    public static McuCam16 FromXyzInViewingConditions(
        double x, double y, double z, McuViewingConditions vc)
    {
        double[][] matrix = XyzToCam16Rgb;
        double rT = x * matrix[0][0] + y * matrix[0][1] + z * matrix[0][2];
        double gT = x * matrix[1][0] + y * matrix[1][1] + z * matrix[1][2];
        double bT = x * matrix[2][0] + y * matrix[2][1] + z * matrix[2][2];

        double rD = vc.RgbD[0] * rT;
        double gD = vc.RgbD[1] * gT;
        double bD = vc.RgbD[2] * bT;

        double rAF = Math.Pow(vc.Fl * Math.Abs(rD) / 100.0, 0.42);
        double gAF = Math.Pow(vc.Fl * Math.Abs(gD) / 100.0, 0.42);
        double bAF = Math.Pow(vc.Fl * Math.Abs(bD) / 100.0, 0.42);
        double rA = McuMath.Signum(rD) * 400.0 * rAF / (rAF + 27.13);
        double gA = McuMath.Signum(gD) * 400.0 * gAF / (gAF + 27.13);
        double bA = McuMath.Signum(bD) * 400.0 * bAF / (bAF + 27.13);

        double a = (11.0 * rA + -12.0 * gA + bA) / 11.0;
        double b = (rA + gA - 2.0 * bA) / 9.0;

        double u = (20.0 * rA + 20.0 * gA + 21.0 * bA) / 20.0;
        double p2 = (40.0 * rA + 20.0 * gA + bA) / 20.0;

        double atanDegrees = Math.Atan2(b, a) * 180.0 / Math.PI;
        double hue = McuMath.SanitizeDegreesDouble(atanDegrees);
        double hueRadians = hue * Math.PI / 180.0;

        double ac = p2 * vc.Nbb;
        double j = 100.0 * Math.Pow(ac / vc.Aw, vc.C * vc.Z);

        double huePrime = hue < 20.14 ? hue + 360 : hue;
        double eHue = 0.25 * (Math.Cos(huePrime * Math.PI / 180.0 + 2.0) + 3.8);
        double p1 = 50000.0 / 13.0 * eHue * vc.Nc * vc.Ncb;
        double t = p1 * Math.Sqrt(a * a + b * b) / (u + 0.305);
        double alpha = Math.Pow(1.64 - Math.Pow(0.29, vc.N), 0.73) * Math.Pow(t, 0.9);
        double c = alpha * Math.Sqrt(j / 100.0);
        return new McuCam16(hue, c, j);
    }

    /// <summary>Port of Cam16.viewed / toInt (default viewing conditions).</summary>
    public int ToInt() => McuColorUtils.ArgbFromXyz(Xyz()[0], Xyz()[1], Xyz()[2]);

    public double[] Xyz()
    {
        McuViewingConditions vc = McuViewingConditions.Default;
        double alpha = _chroma == 0.0 || _j == 0.0 ? 0.0 : _chroma / Math.Sqrt(_j / 100.0);
        double t = Math.Pow(alpha / Math.Pow(1.64 - Math.Pow(0.29, vc.N), 0.73), 1.0 / 0.9);
        double hRad = _hue * Math.PI / 180.0;
        double eHue = 0.25 * (Math.Cos(hRad + 2.0) + 3.8);
        double ac = vc.Aw * Math.Pow(_j / 100.0, 1.0 / vc.C / vc.Z);
        double p1 = eHue * 50000.0 / 13.0 * vc.Nc * vc.Ncb;
        double p2 = ac / vc.Nbb;
        double hSin = Math.Sin(hRad);
        double hCos = Math.Cos(hRad);
        double gamma = 23.0 * (p2 + 0.305) * t / (23.0 * p1 + 11.0 * t * hCos + 108.0 * t * hSin);
        double a = gamma * hCos;
        double b = gamma * hSin;
        double rA = (460.0 * p2 + 451.0 * a + 288.0 * b) / 1403.0;
        double gA = (460.0 * p2 - 891.0 * a - 261.0 * b) / 1403.0;
        double bA = (460.0 * p2 - 220.0 * a - 6300.0 * b) / 1403.0;

        double rCBase = Math.Max(0, 27.13 * Math.Abs(rA) / (400.0 - Math.Abs(rA)));
        double rC = McuMath.Signum(rA) * 100.0 / vc.Fl * Math.Pow(rCBase, 1.0 / 0.42);
        double gCBase = Math.Max(0, 27.13 * Math.Abs(gA) / (400.0 - Math.Abs(gA)));
        double gC = McuMath.Signum(gA) * 100.0 / vc.Fl * Math.Pow(gCBase, 1.0 / 0.42);
        double bCBase = Math.Max(0, 27.13 * Math.Abs(bA) / (400.0 - Math.Abs(bA)));
        double bC = McuMath.Signum(bA) * 100.0 / vc.Fl * Math.Pow(bCBase, 1.0 / 0.42);
        double rF = rC / vc.RgbD[0];
        double gF = gC / vc.RgbD[1];
        double bF = bC / vc.RgbD[2];

        double[][] matrix = Cam16RgbToXyz;
        double x = rF * matrix[0][0] + gF * matrix[0][1] + bF * matrix[0][2];
        double y = rF * matrix[1][0] + gF * matrix[1][1] + bF * matrix[1][2];
        double z = rF * matrix[2][0] + gF * matrix[2][1] + bF * matrix[2][2];
        return [x, y, z];
    }

    private McuCam16(double hue, double chroma, double j)
    {
        _hue = hue; _chroma = chroma; _j = j;
    }
}

/// <summary>Port of hct.HctSolver (sRGB gamut solver for hue/chroma/L*).</summary>
internal static class McuHctSolver
{
    private static readonly double[][] ScaledDiscountFromLinrgb =
    [
        [0.001200833568784504, 0.002389694492170889, 0.0002795742885861124],
        [0.0005891086651375999, 0.0029785502573438758, 0.0003270666104008398],
        [0.00010146692491640572, 0.0005364214359186694, 0.0032979401770712076],
    ];

    private static readonly double[][] LinrgbFromScaledDiscount =
    [
        [1373.2198709594231, -1100.4251190754821, -7.278681089101213],
        [-271.815969077903, 559.6580465940733, -32.46047482791194],
        [1.9622899599665666, -57.173814538844006, 308.7233197812385],
    ];

    private static readonly double[] YFromLinrgb = [0.2126, 0.7152, 0.0722];

    private static readonly double[] CriticalPlanes =
    [
        0.015176349177441876, 0.045529047532325624, 0.07588174588720938, 0.10623444424209313,
        0.13658714259697685, 0.16693984095186062, 0.19729253930674434, 0.2276452376616281,
        0.2579979360165119, 0.28835063437139563, 0.3188300904430532, 0.350925934958123,
        0.3848314933096426, 0.42057480301049466, 0.458183274052838, 0.4976837250274023,
        0.5391024159806381, 0.5824650784040898, 0.6277969426914107, 0.6751227633498623,
        0.7244668422128921, 0.775853049866786, 0.829304845476233, 0.8848452951698498,
        0.942497089126609, 1.0022825574869039, 1.0642236851973577, 1.1283421258858297,
        1.1946592148522128, 1.2631959812511864, 1.3339731595349034, 1.407011200216447,
        1.4823302800086415, 1.5599503113873272, 1.6398909516233677, 1.7221716113234105,
        1.8068114625156377, 1.8938294463134073, 1.9832442801866852, 2.075074464868551,
        2.1693382909216234, 2.2660538449872063, 2.36523901573795, 2.4669114995532007,
        2.5710888059345764, 2.6777882626779785, 2.7870270208169257, 2.898822059350997,
        3.0131901897720907, 3.1301480604002863, 3.2497121605402226, 3.3718988244681087,
        3.4967242352587946, 3.624204428461639, 3.754355295633311, 3.887192587735158,
        4.022731918402185, 4.160988767090289, 4.301978482107941, 4.445716283538092,
        4.592217266055746, 4.741496401646282, 4.893568542229298, 5.048448422192488,
        5.20615066083972, 5.3666897647573375, 5.5300801301023865, 5.696336044816294,
        5.865471690767354, 6.037501145825082, 6.212438385869475, 6.390297286737924,
        6.571091626112461, 6.7548350853498045, 6.941541251256611, 7.131223617812143,
        7.323895587840543, 7.5195704746346665, 7.7182615035334345, 7.919981813454504,
        8.124744458384042, 8.332562408825165, 8.543448553206703, 8.757415699253682,
        8.974476575321063, 9.194643831691977, 9.417930041841839, 9.644347703669503,
        9.873909240696694, 10.106627003236781, 10.342513269534024, 10.58158024687427,
        10.8238400726681, 11.069304815507364, 11.317986476196008, 11.569896988756009,
        11.825048221409341, 12.083451977536606, 12.345119996613247, 12.610063955123938,
        12.878295467455942, 13.149826086772048, 13.42466730586372, 13.702830557985108,
        13.984327217668513, 14.269168601521828, 14.55736596900856, 14.848930523210871,
        15.143873411576273, 15.44220572664832, 15.743938506781891, 16.04908273684337,
        16.35764934889634, 16.66964922287304, 16.985093187232053, 17.30399201960269,
        17.62635644741625, 17.95219714852476, 18.281524751807332, 18.614349837764564,
        18.95068293910138, 19.290534541298456, 19.633915083172692, 19.98083495742689,
        20.331304511189067, 20.685334046541502, 21.042933821039977, 21.404114048223256,
        21.76888489811322, 22.137256497705877, 22.50923893145328, 22.884842241736916,
        23.264076429332462, 23.6469514538663, 24.033477234264016, 24.42366364919083,
        24.817520537484558, 25.21505769858089, 25.61628489293138, 26.021211842414342,
        26.429848230738664, 26.842203703840827, 27.258287870275353, 27.678110301598522,
        28.10168053274597, 28.529008062403893, 28.96010235337422, 29.39497283293396,
        29.83362889318845, 30.276079891419332, 30.722335150426627, 31.172403958865512,
        31.62629557157785, 32.08401920991837, 32.54558406207592, 33.010999283389665,
        33.4802739966603, 33.953417292456834, 34.430438229418264, 34.911345834551085,
        35.39614910352207, 35.88485700094671, 36.37747846067349, 36.87402238606382,
        37.37449765026789, 37.87891309649659, 38.38727753828926, 38.89959975977785,
        39.41588851594697, 39.93615253289054, 40.460400508064545, 40.98864111053629,
        41.520882981230194, 42.05713473317016, 42.597404951718396, 43.141702194811224,
        43.6900349931913, 44.24241185063697, 44.798841244188324, 45.35933162437017,
        45.92389141541209, 46.49252901546552, 47.065252796817916, 47.64207110610409,
        48.22299226451468, 48.808024568002054, 49.3971762874833, 49.9904556690408,
        50.587870934119984, 51.189430279724725, 51.79514187861014, 52.40501387947288,
        53.0190544071392, 53.637271562750364, 54.259673423945976, 54.88626804504493,
        55.517063457223934, 56.15206766869424, 56.79128866487574, 57.43473440856916,
        58.08241284012621, 58.734331877617365, 59.39049941699807, 60.05092333227251,
        60.715611475655585, 61.38457167773311, 62.057811747619894, 62.7353394731159,
        63.417162620860914, 64.10328893648692, 64.79372614476921, 65.48848194977529,
        66.18756403501224, 66.89098006357258, 67.59873767827808, 68.31084450182222,
        69.02730813691093, 69.74813616640164, 70.47333615344107, 71.20291564160104,
        71.93688215501312, 72.67524319850172, 73.41800625771542, 74.16517879925733,
        74.9167682708136, 75.67278210128072, 76.43322770089146, 77.1981124613393,
        77.96744375590167, 78.74122893956174, 79.51947534912904, 80.30219030335869,
        81.08938110306934, 81.88105503125999, 82.67721935322541, 83.4778813166706,
        84.28304815182372, 85.09272707154808, 85.90692527145302, 86.72564993000343,
        87.54890820862819, 88.3767072518277, 89.2090541872801, 90.04595612594655,
        90.88742016217518, 91.73345337380438, 92.58406282226491, 93.43925555268066,
        94.29903859396902, 95.16341895893969, 96.03240364439274, 96.9059996312159,
        97.78421388448044, 98.6670533535366, 99.55452497210776,
    ];

    private static double SanitizeRadians(double angle) =>
        (angle + Math.PI * 8) % (Math.PI * 2);

    private static double TrueDelinearized(double rgbComponent)
    {
        double normalized = rgbComponent / 100.0;
        double dl = normalized <= 0.0031308
            ? normalized * 12.92
            : 1.055 * Math.Pow(normalized, 1.0 / 2.4) - 0.055;
        return dl * 255.0;
    }

    private static double ChromaticAdaptation(double component)
    {
        double af = Math.Pow(Math.Abs(component), 0.42);
        return McuMath.Signum(component) * 400.0 * af / (af + 27.13);
    }

    private static double HueOf(double[] linrgb)
    {
        double[] scaledDiscount = McuMath.MatrixMultiply(linrgb, ScaledDiscountFromLinrgb);
        double rA = ChromaticAdaptation(scaledDiscount[0]);
        double gA = ChromaticAdaptation(scaledDiscount[1]);
        double bA = ChromaticAdaptation(scaledDiscount[2]);
        double a = (11.0 * rA + -12.0 * gA + bA) / 11.0;
        double b = (rA + gA - 2.0 * bA) / 9.0;
        return Math.Atan2(b, a);
    }

    private static bool AreInCyclicOrder(double a, double b, double c)
    {
        double deltaAB = SanitizeRadians(b - a);
        double deltaAC = SanitizeRadians(c - a);
        return deltaAB < deltaAC;
    }

    private static double Intercept(double source, double mid, double target) =>
        (mid - source) / (target - source);

    private static double[] LerpPoint(double[] source, double t, double[] target) =>
        [
            source[0] + (target[0] - source[0]) * t,
            source[1] + (target[1] - source[1]) * t,
            source[2] + (target[2] - source[2]) * t,
        ];

    private static double[] SetCoordinate(double[] source, double coordinate, double[] target, int axis)
    {
        double t = Intercept(source[axis], coordinate, target[axis]);
        return LerpPoint(source, t, target);
    }

    private static bool IsBounded(double x) => 0.0 <= x && x <= 100.0;

    private static double[] NthVertex(double y, int n)
    {
        double kR = YFromLinrgb[0];
        double kG = YFromLinrgb[1];
        double kB = YFromLinrgb[2];
        double coordA = n % 4 <= 1 ? 0.0 : 100.0;
        double coordB = n % 2 == 0 ? 0.0 : 100.0;
        if (n < 4)
        {
            double g = coordA;
            double b = coordB;
            double r = (y - g * kG - b * kB) / kR;
            return IsBounded(r) ? [r, g, b] : [-1.0, -1.0, -1.0];
        }

        if (n < 8)
        {
            double b = coordA;
            double r = coordB;
            double g = (y - r * kR - b * kB) / kG;
            return IsBounded(g) ? [r, g, b] : [-1.0, -1.0, -1.0];
        }

        double ra = coordA;
        double ga = coordB;
        double bb = (y - ra * kR - ga * kG) / kB;
        return IsBounded(bb) ? [ra, ga, bb] : [-1.0, -1.0, -1.0];
    }

    private static double[][] BisectToSegment(double y, double targetHue)
    {
        double[] left = [-1.0, -1.0, -1.0];
        double[] right = left;
        double leftHue = 0.0;
        double rightHue = 0.0;
        bool initialized = false;
        bool uncut = true;
        for (int n = 0; n < 12; n++)
        {
            double[] mid = NthVertex(y, n);
            if (mid[0] < 0)
            {
                continue;
            }

            double midHue = HueOf(mid);
            if (!initialized)
            {
                left = mid;
                right = mid;
                leftHue = midHue;
                rightHue = midHue;
                initialized = true;
                continue;
            }

            if (uncut || AreInCyclicOrder(leftHue, midHue, rightHue))
            {
                uncut = false;
                if (AreInCyclicOrder(leftHue, targetHue, midHue))
                {
                    right = mid;
                    rightHue = midHue;
                }
                else
                {
                    left = mid;
                    leftHue = midHue;
                }
            }
        }

        return [left, right];
    }

    private static double[] Midpoint(double[] a, double[] b) =>
        [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2];

    private static int CriticalPlaneBelow(double x) => (int)Math.Floor(x - 0.5);

    private static int CriticalPlaneAbove(double x) => (int)Math.Ceiling(x - 0.5);

    private static double[] BisectToLimit(double y, double targetHue)
    {
        double[][] segment = BisectToSegment(y, targetHue);
        double[] left = segment[0];
        double leftHue = HueOf(left);
        double[] right = segment[1];
        for (int axis = 0; axis < 3; axis++)
        {
            if (left[axis] != right[axis])
            {
                int lPlane;
                int rPlane;
                if (left[axis] < right[axis])
                {
                    lPlane = CriticalPlaneBelow(TrueDelinearized(left[axis]));
                    rPlane = CriticalPlaneAbove(TrueDelinearized(right[axis]));
                }
                else
                {
                    lPlane = CriticalPlaneAbove(TrueDelinearized(left[axis]));
                    rPlane = CriticalPlaneBelow(TrueDelinearized(right[axis]));
                }

                for (int i = 0; i < 8; i++)
                {
                    if (Math.Abs(rPlane - lPlane) <= 1)
                    {
                        break;
                    }

                    int mPlane = (int)Math.Floor((lPlane + rPlane) / 2.0);
                    double midPlaneCoordinate = CriticalPlanes[mPlane];
                    double[] mid = SetCoordinate(left, midPlaneCoordinate, right, axis);
                    double midHue = HueOf(mid);
                    if (AreInCyclicOrder(leftHue, targetHue, midHue))
                    {
                        right = mid;
                        rPlane = mPlane;
                    }
                    else
                    {
                        left = mid;
                        leftHue = midHue;
                        lPlane = mPlane;
                    }
                }
            }
        }

        return Midpoint(left, right);
    }

    private static double InverseChromaticAdaptation(double adapted)
    {
        double adaptedAbs = Math.Abs(adapted);
        double baseV = Math.Max(0, 27.13 * adaptedAbs / (400.0 - adaptedAbs));
        return McuMath.Signum(adapted) * Math.Pow(baseV, 1.0 / 0.42);
    }

    private static int FindResultByJ(double hueRadians, double chroma, double y)
    {
        double j = Math.Sqrt(y) * 11.0;
        McuViewingConditions vc = McuViewingConditions.Default;
        double tInnerCoeff = 1 / Math.Pow(1.64 - Math.Pow(0.29, vc.N), 0.73);
        double eHue = 0.25 * (Math.Cos(hueRadians + 2.0) + 3.8);
        double p1 = eHue * 50000.0 / 13.0 * vc.Nc * vc.Ncb;
        double hSin = Math.Sin(hueRadians);
        double hCos = Math.Cos(hueRadians);
        for (int iterationRound = 0; iterationRound < 5; iterationRound++)
        {
            double jNormalized = j / 100.0;
            double alpha = chroma == 0.0 || j == 0.0 ? 0.0 : chroma / Math.Sqrt(jNormalized);
            double t = Math.Pow(alpha * tInnerCoeff, 1.0 / 0.9);
            double ac = vc.Aw * Math.Pow(jNormalized, 1.0 / vc.C / vc.Z);
            double p2 = ac / vc.Nbb;
            double gamma = 23.0 * (p2 + 0.305) * t / (23.0 * p1 + 11 * t * hCos + 108.0 * t * hSin);
            double a = gamma * hCos;
            double b = gamma * hSin;
            double rA = (460.0 * p2 + 451.0 * a + 288.0 * b) / 1403.0;
            double gA = (460.0 * p2 - 891.0 * a - 261.0 * b) / 1403.0;
            double bA = (460.0 * p2 - 220.0 * a - 6300.0 * b) / 1403.0;
            double rCScaled = InverseChromaticAdaptation(rA);
            double gCScaled = InverseChromaticAdaptation(gA);
            double bCScaled = InverseChromaticAdaptation(bA);
            double[] linrgb = McuMath.MatrixMultiply(
                [rCScaled, gCScaled, bCScaled], LinrgbFromScaledDiscount);
            if (linrgb[0] < 0 || linrgb[1] < 0 || linrgb[2] < 0)
            {
                return 0;
            }

            double fnj = YFromLinrgb[0] * linrgb[0] + YFromLinrgb[1] * linrgb[1] +
                YFromLinrgb[2] * linrgb[2];
            if (fnj <= 0)
            {
                return 0;
            }

            if (iterationRound == 4 || Math.Abs(fnj - y) < 0.002)
            {
                if (linrgb[0] > 100.01 || linrgb[1] > 100.01 || linrgb[2] > 100.01)
                {
                    return 0;
                }

                return McuColorUtils.ArgbFromLinrgb(linrgb);
            }

            j = j - (fnj - y) * j / (2 * fnj);
        }

        return 0;
    }

    /// <summary>sRGB color with the given hue (degrees), chroma, and L*.</summary>
    public static int SolveToInt(double hueDegrees, double chroma, double lstar)
    {
        if (chroma < 0.0001 || lstar < 0.0001 || lstar > 99.9999)
        {
            return McuColorUtils.ArgbFromLstar(lstar);
        }

        hueDegrees = McuMath.SanitizeDegreesDouble(hueDegrees);
        double hueRadians = hueDegrees / 180 * Math.PI;
        double y = McuColorUtils.YFromLstar(lstar);
        int exactAnswer = FindResultByJ(hueRadians, chroma, y);
        if (exactAnswer != 0)
        {
            return exactAnswer;
        }

        return McuColorUtils.ArgbFromLinrgb(BisectToLimit(y, hueRadians));
    }
}

/// <summary>Port of hct.Hct: CAM16 hue/chroma + L* tone, with sRGB rendering.</summary>
internal sealed class McuHct
{
    private double _hue;
    private double _chroma;
    private double _tone;
    private int _argb;

    public double Hue => _hue;
    public double Chroma => _chroma;
    public double Tone => _tone;
    public int ToArgb() => _argb;

    public static McuHct From(double hue, double chroma, double tone) =>
        new(McuHctSolver.SolveToInt(hue, chroma, tone));

    public static McuHct FromInt(int argb) => new(argb);

    public static bool IsBlue(double hue) => hue >= 250 && hue < 270;
    public static bool IsYellow(double hue) => hue >= 105 && hue < 125;
    public static bool IsCyan(double hue) => hue >= 170 && hue < 207;

    private McuHct(int argb) => SetInternalState(argb);

    private void SetInternalState(int argb)
    {
        _argb = argb;
        McuCam16 cam = McuCam16.FromInt(argb);
        _hue = cam.Hue;
        _chroma = cam.Chroma;
        _tone = McuColorUtils.LstarFromArgb(argb);
    }
}

/// <summary>Port of palettes.TonalPalette: constant hue+chroma, varying tone.</summary>
internal sealed class McuTonalPalette
{
    private readonly Dictionary<int, int> _cache = new();
    private readonly double _hue;
    private readonly double _chroma;

    public double Hue => _hue;
    public double Chroma => _chroma;

    public static McuTonalPalette FromInt(int argb)
    {
        McuHct hct = McuHct.FromInt(argb);
        return new McuTonalPalette(hct.Hue, hct.Chroma);
    }

    public static McuTonalPalette FromHueAndChroma(double hue, double chroma) =>
        new(hue, chroma);

    /// <summary>sRGB color at the given tone (0-100) for this palette's hue/chroma.</summary>
    public int Tone(int tone)
    {
        if (!_cache.TryGetValue(tone, out int argb))
        {
            argb = McuHct.From(_hue, _chroma, tone).ToArgb();
            _cache[tone] = argb;
        }

        return argb;
    }

    private McuTonalPalette(double hue, double chroma)
    {
        _hue = hue;
        _chroma = chroma;
    }
}

/// <summary>Port of contrast.Contrast.</summary>
internal static class McuContrast
{
    private const double ContrastRatioEpsilon = 0.04;
    private const double LuminanceGamutMapTolerance = 0.4;

    public static double RatioOfYs(double y1, double y2)
    {
        double lighter = Math.Max(y1, y2);
        double darker = lighter == y2 ? y1 : y2;
        return (lighter + 5.0) / (darker + 5.0);
    }

    public static double RatioOfTones(double t1, double t2) =>
        RatioOfYs(McuColorUtils.YFromLstar(t1), McuColorUtils.YFromLstar(t2));

    public static double Lighter(double tone, double ratio)
    {
        if (tone < 0.0 || tone > 100.0)
        {
            return -1.0;
        }

        double darkY = McuColorUtils.YFromLstar(tone);
        double lightY = ratio * (darkY + 5.0) - 5.0;
        if (lightY < 0.0 || lightY > 100.0)
        {
            return -1.0;
        }

        double realContrast = RatioOfYs(lightY, darkY);
        double delta = Math.Abs(realContrast - ratio);
        if (realContrast < ratio && delta > ContrastRatioEpsilon)
        {
            return -1.0;
        }

        double returnValue = McuColorUtils.LstarFromY(lightY) + LuminanceGamutMapTolerance;
        return returnValue < 0 || returnValue > 100 ? -1.0 : returnValue;
    }

    public static double LighterUnsafe(double tone, double ratio)
    {
        double lighterSafe = Lighter(tone, ratio);
        return lighterSafe < 0.0 ? 100.0 : lighterSafe;
    }

    public static double Darker(double tone, double ratio)
    {
        if (tone < 0.0 || tone > 100.0)
        {
            return -1.0;
        }

        double lightY = McuColorUtils.YFromLstar(tone);
        double darkY = (lightY + 5.0) / ratio - 5.0;
        if (darkY < 0.0 || darkY > 100.0)
        {
            return -1.0;
        }

        double realContrast = RatioOfYs(lightY, darkY);
        double delta = Math.Abs(realContrast - ratio);
        if (realContrast < ratio && delta > ContrastRatioEpsilon)
        {
            return -1.0;
        }

        double returnValue = McuColorUtils.LstarFromY(darkY) - LuminanceGamutMapTolerance;
        return returnValue < 0 || returnValue > 100 ? -1.0 : returnValue;
    }

    public static double DarkerUnsafe(double tone, double ratio) =>
        Math.Max(0.0, Darker(tone, ratio));
}