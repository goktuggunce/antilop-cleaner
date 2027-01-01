using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace AntilopCleaner.App;

internal sealed record ReleaseUpdate(string Tag, Version Version, string Asset, string Digest, long Bytes);

internal static class ReleaseClient
{
    const string Repo = "goktuggunce/antilop-cleaner";
    const string Signer = "FFAFE4605DB0B99A87DBEB40A7A3832277C23CE8528E67411573ABFE67098645";
    internal static readonly Version Current = typeof(ReleaseClient).Assembly.GetName().Version;
    internal static readonly string Cli = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "GitHub CLI", "gh.exe");

    // Only normalized numeric tags and fixed installer names are ever passed to gh.
    internal static ReleaseUpdate? Parse(string response, Version current)
    {
        using var reader = new StringReader(response);
        var tag = reader.ReadLine() ?? "";
        if (!Regex.IsMatch(tag, @"^v?[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}$") ||
            !Version.TryParse(tag.TrimStart('v'), out var version)) throw new InvalidDataException();
        if (version <= current) return null;

        while (reader.ReadLine() is string line)
        {
            var fields = line.Split('\t');
            if (fields.Length != 3 || !Regex.IsMatch(fields[1], "^sha256:[0-9a-fA-F]{64}$") ||
                !long.TryParse(fields[2], out var size) || size <= 0 || size > 100 * 1024 * 1024) continue;
            if (fields[0] == $"Antilop-Cleaner-Setup-v{version}.exe" ||
                fields[0] == "Antilop.Cleaner.Setup.exe" || fields[0] == "Antilop-Cleaner-Setup.exe")
                return new ReleaseUpdate(tag, version, fields[0], fields[1].Substring(7), size);
        }
        throw new InvalidDataException();
    }

    static string Run(string args, string directory, int timeout, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo(Cli, args)
        {
            WorkingDirectory = directory, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.EnvironmentVariables["GH_PROMPT_DISABLED"] = "1";
        info.EnvironmentVariables["GH_NO_UPDATE_NOTIFIER"] = "1";
        using var p = Process.Start(info) ?? throw new IOException();
        using var stop = token.Register(() => { try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) { } });
        var output = p.StandardOutput.ReadToEndAsync();
        p.BeginErrorReadLine();
        if (!p.WaitForExit(timeout)) { p.Kill(); throw new TimeoutException(); }
        token.ThrowIfCancellationRequested();
        if (p.ExitCode != 0) throw new IOException();
        return output.GetAwaiter().GetResult();
    }

    internal static ReleaseUpdate? Check(CancellationToken token, Version? current = null) =>
        Parse(Run($"api --hostname github.com repos/{Repo}/releases/latest --jq \".tag_name, (.assets[] | [.name,.digest,.size] | @tsv)\"",
            AppDomain.CurrentDomain.BaseDirectory, 15000, token), current ?? Current);

    internal static void Download(ReleaseUpdate update, string path, CancellationToken token)
    {
        Run($"release download {update.Tag} --repo github.com/{Repo} --pattern {update.Asset} --output {Path.GetFileName(path)}",
            Path.GetDirectoryName(path)!, 120000, token);
    }

    static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "");

    // Keep this read lock until the Windows loader has opened the verified image.
    internal static FileStream Verify(ReleaseUpdate update, string path)
    {
        var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            using var sha = SHA256.Create();
            if (stream.Length != update.Bytes ||
                !Hex(sha.ComputeHash(stream)).Equals(update.Digest, StringComparison.OrdinalIgnoreCase) ||
                !TrustedSignature(path)) throw new InvalidDataException();
            using var cert = X509Certificate.CreateFromSignedFile(path);
            var info = FileVersionInfo.GetVersionInfo(path);
            if (Hex(sha.ComputeHash(cert.GetRawCertData())) != Signer ||
                info.ProductName?.Trim() != "Antilop Cleaner" ||
                info.ProductVersion?.Trim() != update.Version.ToString()) throw new InvalidDataException();
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TrustFile { public uint Size; public IntPtr Path, Handle, Subject; }
    [StructLayout(LayoutKind.Sequential)]
    struct TrustData
    {
        public uint Size;
        public IntPtr Policy, Client;
        public uint UI, Revocation, Choice;
        public IntPtr File;
        public uint StateAction;
        public IntPtr State, Url;
        public uint Flags, Context;
        public IntPtr Settings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

    static unsafe bool TrustedSignature(string path)
    {
        var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
        fixed (char* name = path)
        {
            var file = new TrustFile { Size = (uint)sizeof(TrustFile), Path = (IntPtr)name };
            // No UI, file subject, local certificate cache only.
            var data = new TrustData { Size = (uint)sizeof(TrustData), UI = 2, Choice = 1, File = (IntPtr)(&file), Flags = 0x1000 };
            return WinVerifyTrust(new IntPtr(-1), ref action, ref data) == 0;
        }
    }
}
