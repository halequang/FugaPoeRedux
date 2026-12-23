namespace PoeRedux.Patches.ModColors;

/// <summary>How far apart two colors look. The CC rules are in docs/product/requirements.md.</summary>
public static class ColorSight
{
    /// <summary>Colors closer than this are easy to mix up in a line of text.</summary>
    public const double Close = 20;

    /// <summary>The blue in which the game prints a mod line that no patch colored.</summary>
    public static readonly Rgb GameBlue = new(136, 136, 255);

    /// <summary>The CIE76 difference: 0 for the same color, over 100 for red and blue.</summary>
    public static double Difference(Rgb a, Rgb b) => Difference(Linear(a), Linear(b));

    /// <summary>The same for light in linear RGB, so that a test can simulate another sight before.</summary>
    internal static double Difference(double[] a, double[] b)
    {
        var (x, y) = (Lab(a), Lab(b));
        return Math.Sqrt(x.Zip(y, (p, q) => (p - q) * (p - q)).Sum());
    }

    /// <summary>The contrast on black, from 1 to 21.</summary>
    public static double ContrastOnBlack(Rgb color) => (Xyz(Linear(color))[1] + 0.05) / 0.05;

    internal static double[] Linear(Rgb color) =>
        [.. new[] { color.R, color.G, color.B }.Select(v => v / 255.0).Select(v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4))];

    private static double[] Xyz(double[] linear)
    {
        var (r, g, b) = (Math.Clamp(linear[0], 0, 1), Math.Clamp(linear[1], 0, 1), Math.Clamp(linear[2], 0, 1));
        return
        [
            0.4124564 * r + 0.3575761 * g + 0.1804375 * b,
            0.2126729 * r + 0.7151522 * g + 0.0721750 * b,
            0.0193339 * r + 0.1191920 * g + 0.9503041 * b,
        ];
    }

    private static double[] Lab(double[] linear)
    {
        var white = Xyz([1, 1, 1]);
        var f = Xyz(linear).Zip(white, (v, w) => v / w)
            .Select(t => t > 216.0 / 24389 ? Math.Cbrt(t) : (24389.0 / 27 * t + 16) / 116).ToArray();
        return [116 * f[1] - 16, 500 * (f[0] - f[1]), 200 * (f[1] - f[2])];
    }
}
