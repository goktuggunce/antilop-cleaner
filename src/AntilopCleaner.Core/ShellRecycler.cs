using System.Runtime.InteropServices;
namespace AntilopCleaner.Core;

public sealed class ShellRecycler(IntPtr owner) : IRecycler
{
    // ALLOWUNDO | NOCONFIRMATION | SILENT | WANTNUKEWARNING: öğe kutuya sığmazsa Windows kalıcı silmeden önce sorar.
    const ushort Flags = 0x0040 | 0x0010 | 0x0004 | 0x4000;

    public Text? Recycle(string path)
    {
        Text? result = null;
        var t = new Thread(() =>
        {
            var op = new SHFILEOPSTRUCT { hwnd = owner, wFunc = 3, pFrom = path + "\0", fFlags = Flags };
            var code = SHFileOperation(ref op);
            result = op.fAnyOperationsAborted ? new Text("Taşımaktan vazgeçildi", "Move was cancelled") : code != 0 || Disk.Exists(path) ? new Text("Geri Dönüşüm Kutusu'na taşınamadı", "Could not be moved to the Recycle Bin") : null;
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        return result;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd; public uint wFunc; public string pFrom; public string? pTo; public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted; public IntPtr hNameMappings; public string? lpszProgressTitle;
    }
    [DllImport("shell32", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")] static extern int SHFileOperation(ref SHFILEOPSTRUCT op);
}
