namespace AntilopCleaner.Core;

/// <summary>Ölçülmüş bir klasör. Yalnızca okunur; bu ekranda silme yoktur.</summary>
public sealed class SpaceNode(string name, SpaceNode? parent)
{
    public string Name => name;
    public SpaceNode? Parent => parent;
    public string Path => parent is null ? name : System.IO.Path.Combine(parent.Path, name);
    public long Size { get; internal set; }
    public bool Unreadable { get; internal set; }
    public IReadOnlyList<SpaceNode> Folders { get; internal set; } = [];
}

public sealed record SpaceFile(string Name, string Path, long Size);

/// <summary>Klasörleri çok sayıda iş parçacığına dağıtarak ölçer.</summary>
public sealed class SpaceScanner
{
    const FileAttributes OnlyInCloud = (FileAttributes)0x400000 | FileAttributes.Offline; // diskte yer kaplamaz
    long _measured;
    /// <summary>Çekirdek sayısından fazladır: ilk taramada iş parçacıkları çoğunlukla diskin yanıtını bekler.</summary>
    public int Threads { get; init; } = 32;
    public long Measured => Interlocked.Read(ref _measured);

    public SpaceNode Scan(string root, CancellationToken ct)
    {
        var top = new SpaceNode(root, null);
        Crowd.Run([(Node: top, Path: root)], Threads, (x, add) => { Measure(x.Node, x.Path); foreach (var f in x.Node.Folders) add((f, Path.Combine(x.Path, f.Name))); }, ct);
        AddUp(top); return top;
    }

    void Measure(SpaceNode node, string path)
    {
        List<SpaceNode>? folders = null; long own = 0;
        try
        {
            Disk.Each(path, (in Disk.Found f) =>
            {
                if (!f.IsFolder) own += f.Has(OnlyInCloud) ? 0 : f.Size;
                else if (!f.IsLink) (folders ??= []).Add(new(f.Name, node)); // başka yere götüren bağlantılar iki kez sayılmasın
            });
        }
        catch (Exception e) when (e is DirectoryNotFoundException or FileNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { node.Unreadable = true; }
        node.Size = own; if (folders is not null) node.Folders = folders.ToArray();
        Interlocked.Add(ref _measured, own);
    }

    static long AddUp(SpaceNode n) { foreach (var f in n.Folders) n.Size += AddUp(f); return n.Size; }

    /// <summary>Klasörün doğrudan içindeki dosyalar, büyükten küçüğe.</summary>
    public static IReadOnlyList<SpaceFile> Files(string folder)
    {
        var list = new List<SpaceFile>();
        try { Disk.Each(folder, (in Disk.Found f) => { if (!f.IsFolder) { var n = f.Name; list.Add(new(n, Path.Combine(folder, n), f.Has(OnlyInCloud) ? 0 : f.Size)); } }); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list.OrderByDescending(f => f.Size).ToList();
    }
}
