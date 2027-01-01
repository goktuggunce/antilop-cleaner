namespace AntilopCleaner.Core;

public sealed record Inspection(long Size, DateTime TouchedUtc, bool HasProjectFiles);

public static class SafeFs
{
    static readonly HashSet<string> ProjectExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".blend", ".fbx", ".psd", ".unity", ".prefab", ".cs", ".sln", ".csproj", ".ipynb", ".tex",
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".prproj", ".aep", ".kra"
    };

    /// <summary>Doğrudan içindekiler. Bağlantılar atlanır, okunamayan klasör boş sayılır.</summary>
    public static IReadOnlyList<Entry> Children(string dir)
    {
        var list = new List<Entry>();
        if (Disk.IsPlainFolder(dir))
            try { Disk.Each(dir, (in Disk.Found f) => { if (!f.IsReparse) list.Add(f.In(dir)); }); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list;
    }

    public static IEnumerable<Entry> FilesUnder(string dir)
    {
        var folders = new Stack<string>(); folders.Push(dir);
        while (folders.Count > 0)
            foreach (var e in Children(folders.Pop())) if (e.IsFolder) folders.Push(e.FullName); else yield return e;
    }

    /// <summary>Tamamı okunamayan klasör için null döner; okunamayan şey silinmez.</summary>
    public static Inspection? Inspect(Entry entry, CancellationToken ct)
    {
        if (!entry.IsFolder) return new(entry.Length, entry.TouchedUtc, ProjectExtensions.Contains(entry.Extension));
        var all = new Inspection(0, entry.TouchedUtc, false); var folders = new Stack<string>(); folders.Push(entry.FullName);
        try
        {
            // Küçük klasörler tek başına, yüz binlerce dosyalı olanlar çok iş parçacığıyla gezilir.
            for (var n = 0; folders.Count > 0 && n < 300; n++) { ct.ThrowIfCancellationRequested(); all = Merge(all, Look(folders.Pop(), folders.Push)); }
            var gate = new object();
            Crowd.Run(folders, 12, (dir, add) => { var one = Look(dir, add); lock (gate) all = Merge(all, one); }, ct);
            return all;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static Inspection Merge(Inspection a, Inspection b) => new(a.Size + b.Size, a.TouchedUtc > b.TouchedUtc ? a.TouchedUtc : b.TouchedUtc, a.HasProjectFiles || b.HasProjectFiles);

    static Inspection Look(string dir, Action<string> addFolder)
    {
        long size = 0; var touched = DateTime.MinValue; var project = false;
        Disk.Each(dir, (in Disk.Found f) =>
        {
            if (f.IsReparse) return;
            var t = f.TouchedUtc; if (t > touched) touched = t;
            var name = f.Name;
            if (f.IsFolder) { project |= name.Equals(".git", StringComparison.OrdinalIgnoreCase); addFolder(Path.Combine(dir, name)); }
            else { size += f.Size; project = project || ProjectExtensions.Contains(Path.GetExtension(name)); }
        });
        return new(size, touched, project);
    }

    /// <summary>"C:\..." biçiminde tam bir yol mu?</summary>
    public static bool IsFullPath(string? p) => p is { Length: >= 3 } && char.IsLetter(p[0]) && p[1] == ':' && p[2] == '\\';

    /// <summary>Yol gerçekten kökün altında mı ve arada başka yere götüren bir bağlantı yok mu?</summary>
    public static bool IsSafeTarget(string root, string path)
    {
        if (!IsFullPath(root) || !IsFullPath(path)) return false;
        if (!Path.GetFullPath(path).Equals(path, StringComparison.Ordinal)) return false;
        var fullRoot = Path.GetFullPath(root).TrimEnd('\\');
        if (!path.StartsWith(fullRoot + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        for (var p = path; p is not null && p.Length >= fullRoot.Length; p = Path.GetDirectoryName(p))
            if (Disk.IsLink(p)) return false;
        return true;
    }
}
