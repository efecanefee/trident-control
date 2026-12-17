namespace TridentControl.Core.Fan;

/// <summary>
/// Anakart koduna (Win32_BaseBoard.Product) göre HP ailesi. Model adı yetmiyor: "Victus 16-s0xxx" ile
/// klasik Victus aynı adı taşır ama farklı komut ister. Listede olmayan kartta eski tahmin yolu kullanılır.
/// </summary>
public static class HpBoards
{
    private static readonly HashSet<string> VictusS = new(StringComparer.OrdinalIgnoreCase)
    { "8A3D", "8B2F", "8BBE", "8BD4", "8BD5", "8C99", "8C9C", "8DE1" };

    private static readonly HashSet<string> OmenV1 = new(StringComparer.OrdinalIgnoreCase)
    {
        "8902", "8A44", "8A4D", "8BAA", "8BA9", "8BAB", "8BB3", "8BC2", "8BCA", "8BCD", "8C76", "8C77", "8C78",
        "8D26", "8D3F", "8D40", "8D41", "8D42", "8D87", "8D88", "8DD0", "8DD6", "8E35", "8E41", "8F1C",
    };

    public static HpThermalFamily? Lookup(string? board) =>
        board is null ? null
        : VictusS.Contains(board.Trim()) ? HpThermalFamily.VictusS
        : OmenV1.Contains(board.Trim()) ? HpThermalFamily.OmenV1
        : null;
}

/// <summary>BIOS'un fan tablosu: 2 bayt başlık (fan sayısı, bilinmeyen), sonra üçlüler (işlemci, ekran kartı, ses).</summary>
public sealed record HpFanTable(IReadOnlyList<(int Cpu, int Gpu)> Levels)
{
    /// <summary>Tablodaki en düşük, sıfır olmayan seviye. 0 "otomatik" demek olduğundan asla sessiz seviye sayılmaz.</summary>
    public (int Cpu, int Gpu)? Lowest => Levels.Count == 0 ? null : Levels.MinBy(l => l.Cpu + l.Gpu);

    public static HpFanTable? Parse(byte[] data)
    {
        if (data.Length < 5 || data[0] == 0) return null;
        var list = new List<(int, int)>();
        for (var i = 2; i + 2 < data.Length; i += 3)
        {
            // İlk satır "fanlar duruyor" (0,0) olabilir; tablo bittikten sonraki dolgu da sıfırdır.
            if (data[i] == 0 && data[i + 1] == 0) { if (list.Count > 0) break; continue; }
            if (data[i] > 0 && data[i + 1] > 0) list.Add((data[i], data[i + 1]));
        }
        return list.Count == 0 ? null : new HpFanTable(list);
    }
}
