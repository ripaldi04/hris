using System.Globalization;

namespace HRIS.Web.Models;

/// <summary>Warna seri grafik. Urutan tetap (tidak diputar ulang) supaya warna mengikuti data yang sama di semua grafik.</summary>
public static class ChartColors
{
    public const string Series1 = "var(--series-1)"; // biru
    public const string Series2 = "var(--series-2)"; // oranye
    public const string Series3 = "var(--series-3)"; // hijau toska
    public const string Series4 = "var(--series-4)"; // kuning
}

public record ChartSeries(string Name, string Color);

/// <summary>Satu kolom pada grafik kolom; <see cref="Values"/> berisi satu nilai per seri (ditumpuk dari bawah).</summary>
public record ColumnGroup(string Label, string FullLabel, decimal[] Values);

public record ColumnChartModel(
    string Title, string? Subtitle, IReadOnlyList<ChartSeries> Series, IReadOnlyList<ColumnGroup> Columns,
    Func<decimal, string> Format, string EmptyText, string LabelHeader, bool Integer = true,
    Func<decimal, string>? DetailFormat = null)
{
    /// <summary>Format untuk tooltip dan tabel data; sumbu memakai <see cref="Format"/> yang lebih ringkas.</summary>
    public Func<decimal, string> Detail => DetailFormat ?? Format;

    public bool IsEmpty => Columns.Count == 0 || Columns.All(c => c.Values.Sum() == 0);
}

public record BarItem(string Label, decimal Value);

public record BarListModel(
    string Title, string? Subtitle, IReadOnlyList<BarItem> Items, string Color,
    Func<decimal, string> Format, string EmptyText, string LabelHeader, string ValueHeader)
{
    public bool IsEmpty => Items.Count == 0 || Items.All(i => i.Value == 0);
}

public record DonutSlice(string Label, decimal Value, string Color);

public record DonutModel(
    string Title, string? Subtitle, IReadOnlyList<DonutSlice> Slices, string CenterLabel,
    Func<decimal, string> Format, string EmptyText)
{
    public decimal Total => Slices.Sum(s => s.Value);
    public bool IsEmpty => Total == 0;
}

/// <summary>Format angka untuk grafik dan kartu ringkasan (gaya Indonesia).</summary>
public static class ChartFormat
{
    private static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");

    public static string Number(decimal v) => v.ToString("#,0", Id);

    public static string People(decimal v) => $"{Number(v)} orang";

    public static string Hours(decimal v) => $"{v.ToString("0.#", Id)} jam";

    public static string Rupiah(decimal v) => "Rp " + v.ToString("#,0", Id);

    /// <summary>Rupiah ringkas untuk sumbu grafik: Rp 12,5 jt, Rp 1,2 M.</summary>
    public static string RupiahShort(decimal v) => Math.Abs(v) switch
    {
        >= 1_000_000_000 => $"Rp {(v / 1_000_000_000).ToString("0.#", Id)} M",
        >= 1_000_000 => $"Rp {(v / 1_000_000).ToString("0.#", Id)} jt",
        >= 1_000 => $"Rp {(v / 1_000).ToString("0.#", Id)} rb",
        _ => "Rp " + v.ToString("0", Id),
    };

    /// <summary>
    /// Garis bantu sumbu dengan jarak "bulat" (1, 2, 5 × 10ⁿ), paling banyak sekitar 4 garis.
    /// Untuk data bilangan bulat (jumlah orang) jaraknya minimal 1, jadi label sumbu tidak pernah pecahan.
    /// </summary>
    public static (decimal Top, decimal Step) NiceTicks(decimal max, bool integer)
    {
        if (max <= 0) return (1, 1);
        var raw = (double)max / 4;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var step = new[] { 1, 2, 5, 10 }.Select(m => m * magnitude).First(s => s >= raw);
        var stepDec = (decimal)step;
        if (integer) stepDec = Math.Max(1, Math.Ceiling(stepDec));
        var top = Math.Ceiling(max / stepDec) * stepDec;
        return (top, stepDec);
    }
}
