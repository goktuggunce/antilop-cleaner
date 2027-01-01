using System.IO;
using System.Windows;
using AntilopCleaner.Core;
namespace AntilopCleaner.App;

public enum SpaceKind { Folder, File, Rest, Unmeasured }

public sealed class SpaceRow(SpaceKind kind, string name, string path, long size, long whole, SpaceNode? node = null, int count = 0) : Observable
{
    public SpaceNode? Node => node;
    public string Path => path;
    public bool CanOpen => node is { Unreadable: false, Size: > 0 };
    public string Icon => kind switch { SpaceKind.Folder => "\uE8B7", SpaceKind.File => "\uE8A5", _ => "\uE712" };
    public string Name => kind switch { SpaceKind.Rest => S($"Diğer {Sizes.Items(count)}", $"{Sizes.Items(count)} more"), SpaceKind.Unmeasured => S("Ölçülemeyen yer", "Could not be measured"), _ => name };
    public string Note => kind == SpaceKind.Unmeasured ? S("Yönetici izni isteyen klasörler ve Windows'un disk kayıtları.", "Folders that need administrator rights, and Windows disk records.")
        : KnownPlaces.NoteFor(path)?.ToString() ?? (node is { Unreadable: true } ? S("Bu klasörü okumak için yönetici izni gerekiyor.", "Reading this folder needs administrator rights.") : "");
    public Visibility NoteVisibility => Show(Note.Length > 0);
    public string Size => node is { Unreadable: true, Size: 0 } ? S("Ölçülemedi", "Not measured") : Sizes.Text(size);
    public GridLength Part => new(Math.Max(0, Math.Min(1, whole <= 0 ? 0 : (double)size / whole)), GridUnitType.Star);
    public GridLength Left => new(1 - Part.Value, GridUnitType.Star);
    public Visibility OpenVisibility => CanOpen ? Visibility.Visible : Visibility.Hidden;
    public Visibility RevealVisibility => kind is SpaceKind.Folder or SpaceKind.File ? Visibility.Visible : Visibility.Hidden;
    public void Relabel() => AllChanged();
}

public sealed record Crumb(string Name, SpaceNode Node, bool IsLast)
{
    public Visibility Arrow => IsLast ? Visibility.Collapsed : Visibility.Visible;
    public FontWeight Weight => IsLast ? FontWeights.SemiBold : FontWeights.Normal;
}

/// <summary>Ölçülen diskte gezinme. Bilerek silme yeteneği yoktur.</summary>
public sealed class SpaceViewModel : Observable
{
    const int Shown = 100;
    long _used; int _turn;
    public SpaceNode? Root { get; private set; }
    public SpaceNode? Current { get; private set; }
    public IReadOnlyList<SpaceRow> Rows { get; private set; } = [];
    public IReadOnlyList<Crumb> Crumbs { get; private set; } = [];
    public string Summary => Current is null ? "" : Sizes.Text(Current.Size);
    public bool CanGoUp => Current?.Parent is not null;
    public Visibility EmptyVisible => Show(Rows.Count == 0);

    public Task SetAsync(SpaceNode root, long used) { (Root, _used) = (root, used); return OpenAsync(root); }
    public void Clear() { _turn++; Root = Current = null; Rows = []; Crumbs = []; AllChanged(); }
    public Task UpAsync() => Current?.Parent is { } p ? OpenAsync(p) : Task.CompletedTask;

    public async Task OpenAsync(SpaceNode node)
    {
        var turn = ++_turn;
        var rows = await Task.Run(() => Build(node));
        if (turn != _turn) return; // bu arada başka klasöre geçildi
        Current = node; Rows = rows;
        var path = new List<SpaceNode>(); for (var n = node; n is not null; n = n.Parent) path.Insert(0, n);
        Crumbs = path.Select((n, i) => new Crumb(n.Parent is null ? n.Name.TrimEnd('\\') : n.Name, n, i == path.Count - 1)).ToList();
        AllChanged();
    }

    List<SpaceRow> Build(SpaceNode node)
    {
        var whole = node.Parent is null ? Math.Max(_used, node.Size) : node.Size;
        var all = node.Folders.Where(f => f.Size > 0).Select(f => new { f.Size, Row = new SpaceRow(SpaceKind.Folder, f.Name, f.Path, f.Size, whole, f) })
            .Concat(SpaceScanner.Files(node.Path).Where(f => f.Size > 0).Select(f => new { f.Size, Row = new SpaceRow(SpaceKind.File, f.Name, f.Path, f.Size, whole) }))
            .OrderByDescending(x => x.Size).ToList();
        var rows = all.Take(Shown).Select(x => x.Row).ToList();
        if (all.Count > Shown) rows.Add(new(SpaceKind.Rest, "", "", all.Skip(Shown).Sum(x => x.Size), whole, count: all.Count - Shown));
        rows.AddRange(node.Folders.Where(f => f is { Unreadable: true, Size: 0 }).Take(Shown).Select(f => new SpaceRow(SpaceKind.Folder, f.Name, f.Path, 0, whole, f)));
        if (node.Parent is null && _used - node.Size is var gap && gap > 100L << 20) rows.Insert(rows.TakeWhile((r, i) => i < all.Count && i < Shown && all[i].Size > gap).Count(), new(SpaceKind.Unmeasured, "", "", gap, whole));
        return rows;
    }
    public void Relabel() { foreach (var r in Rows) r.Relabel(); AllChanged(); }
}
