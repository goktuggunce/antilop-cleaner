using System.ComponentModel;
using System.Runtime.InteropServices;
namespace AntilopCleaner.Core;

/// <summary>Bir klasörde bulunan dosya veya klasör.</summary>
public sealed record Entry(string FullName, string Name, bool IsFolder, long Length, DateTime TouchedUtc)
{
    public string Extension => Path.GetExtension(Name);
}

/// <summary>Windows'un dosya işlevleri. \\?\ öneki sayesinde 260 karakterden uzun yollar da okunur ve silinir.</summary>
public static unsafe class Disk
{
    const int NotFound = 2, PathNotFound = 3, Denied = 5, NoMoreFiles = 18;
    const uint NameSurrogate = 0x20000000; // kısayol klasörü ve sembolik bağlantı; OneDrive dosyaları bu sınıfa girmez

    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)]
    public struct Found
    {
        internal uint Attributes; internal long Created, Accessed, Written; internal uint SizeHigh, SizeLow, Tag, Reserved;
        internal fixed char Chars[260]; internal fixed char Short[14];
        public readonly bool Has(FileAttributes a) => (Attributes & (uint)a) != 0;
        public readonly bool IsFolder => Has(FileAttributes.Directory);
        public readonly bool IsReparse => Has(FileAttributes.ReparsePoint);
        public readonly bool IsLink => IsReparse && (Tag & NameSurrogate) != 0;
        public readonly long Size => (long)SizeHigh << 32 | SizeLow;
        // Arşivden çıkan dosyalar eski "değiştirilme" tarihini korur; oluşturulma tarihi de sayılmalı.
        public readonly DateTime TouchedUtc => DateTime.FromFileTimeUtc(Math.Max(0, Math.Max(Created, Written)));
        public readonly string Name { get { fixed (char* c = Chars) return new(c); } }
        internal readonly bool IsDots { get { fixed (char* c = Chars) return c[0] == '.' && (c[1] == 0 || c[1] == '.' && c[2] == 0); } }
        public readonly Entry In(string folder) { var n = Name; return new(Path.Combine(folder, n), n, IsFolder, Size, TouchedUtc); }
    }
    public delegate void Visitor(in Found f);

    /// <summary>Klasörün doğrudan içindekileri dolaşır. Okunamazsa hata verir.</summary>
    public static void Each(string folder, Visitor visit)
    {
        var h = FindFirstFileExW(Long(Path.Combine(folder, "*")), 1, out var f, 0, IntPtr.Zero, 2); // kısa adlar istenmez, büyük parçalar halinde okunur
        if (h == new IntPtr(-1)) { var e = Marshal.GetLastWin32Error(); if (e == NotFound) return; throw Error(e, folder); }
        try
        {
            do if (!f.IsDots) visit(in f); while (FindNextFileW(h, out f));
            var e = Marshal.GetLastWin32Error(); if (e != NoMoreFiles) throw Error(e, folder);
        }
        finally { FindClose(h); }
    }

    static uint Attributes(string path) => GetFileAttributesW(Long(path));
    public static bool Exists(string path) => Attributes(path) != uint.MaxValue;

    static Found? Look(string path)
    {
        var h = FindFirstFileExW(Long(path), 1, out var f, 0, IntPtr.Zero, 0);
        if (h == new IntPtr(-1)) { var e = Marshal.GetLastWin32Error(); if (e is NotFound or PathNotFound) return null; throw Error(e, path); }
        FindClose(h); return f;
    }
    public static Entry? Get(string path) => Look(path) is { } f ? f.In(Path.GetDirectoryName(path)!) : null;

    /// <summary>Başka yere götüren bir bağlantı mı? Emin olunamazsa evet sayılır.</summary>
    public static bool IsLink(string path)
    {
        var a = Attributes(path);
        if (a == uint.MaxValue) return Marshal.GetLastWin32Error() is not (NotFound or PathNotFound);
        if ((a & (uint)FileAttributes.ReparsePoint) == 0) return false;
        try { return Look(path) is not { } f || f.IsLink; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return true; }
    }
    public static bool IsPlainFolder(string path) => Attributes(path) is var a && a != uint.MaxValue && (a & (uint)FileAttributes.Directory) != 0 && !IsLink(path);

    public static void Move(string from, string to) { if (!MoveFileExW(Long(from), Long(to), 0)) throw Error(Marshal.GetLastWin32Error(), from); }

    public static void DeleteFile(string path)
    {
        if (DeleteFileW(Long(path)) || Retry(path, DeleteFileW)) return;
        var e = Marshal.GetLastWin32Error(); if (e is not (NotFound or PathNotFound)) throw Error(e, path);
    }

    /// <summary>Klasörü içindekilerle siler. Bağlantıların yalnızca kendisi silinir, gösterdikleri yere girilmez.</summary>
    public static void DeleteFolder(string path)
    {
        Exception? first = null; var inside = new List<(string Name, bool Folder, bool Link)>();
        Each(path, (in Found f) => inside.Add((f.Name, f.IsFolder, f.IsReparse)));
        foreach (var (name, folder, link) in inside)
        {
            var p = Path.Combine(path, name);
            try { if (!folder) DeleteFile(p); else if (link) RemoveFolder(p); else DeleteFolder(p); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { first ??= e; }
        }
        if (first is not null) throw first;
        RemoveFolder(path);
    }
    static void RemoveFolder(string path)
    {
        if (RemoveDirectoryW(Long(path)) || Retry(path, RemoveDirectoryW)) return;
        var e = Marshal.GetLastWin32Error(); if (e is not (NotFound or PathNotFound)) throw Error(e, path);
    }
    // Salt okunur işareti silmeyi engeller; yalnızca o durumda kaldırılıp bir kez daha denenir.
    static bool Retry(string path, Func<string, bool> delete)
    {
        var error = Marshal.GetLastWin32Error(); var a = Attributes(path);
        if (error == Denied && a != uint.MaxValue && (a & 1) != 0 && SetFileAttributesW(Long(path), a & ~1u)) return delete(Long(path));
        SetLastError(error); return false;
    }

    static string Long(string path) => path.StartsWith(@"\\", StringComparison.Ordinal) ? path : @"\\?\" + path;
    static Exception Error(int code, string path)
    {
        var m = new Win32Exception(code).Message + " " + path;
        return code switch { Denied => new UnauthorizedAccessException(m), PathNotFound => new DirectoryNotFoundException(m), NotFound => new FileNotFoundException(m), _ => new IOException(m) };
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileExW(string name, int level, out Found data, int op, IntPtr filter, int flags);
    [DllImport("kernel32", SetLastError = true)] static extern bool FindNextFileW(IntPtr h, out Found data);
    [DllImport("kernel32")] static extern bool FindClose(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFileAttributesW(string path);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetFileAttributesW(string path, uint a);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileExW(string from, string to, int flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFileW(string path);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool RemoveDirectoryW(string path);
    [DllImport("kernel32", SetLastError = true)] static extern void SetLastError(int code);
}
