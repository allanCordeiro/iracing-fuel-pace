using FuelPace.App.Overlay;

namespace FuelPace.Preview;

/// <summary>
/// Writes the v3 overlay review previews (SVG, PRD v3 V3-10) from fixed views that reproduce the mocks. Default folder
/// <c>docs/v3/preview</c>; <c>args[0]</c> picks another one; the v3.1 ones (PRD V31-12) go to <c>docs/v3.1/preview</c>, or <c>args[1]</c>.
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : Path.Combine("docs", "v3", "preview");
        int n = GlancePreviews.WriteAll(dir);
        Console.WriteLine($"{n} previews written to {dir}");
        string dir31 = args.Length > 1 ? args[1] : Path.Combine("docs", "v3.1", "preview");
        n = GlancePreviews.WriteAllV31(dir31);
        Console.WriteLine($"{n} v3.1 previews written to {dir31}");
        return 0;
    }
}
