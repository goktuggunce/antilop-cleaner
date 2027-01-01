using System.Net.Http;
using System.Diagnostics;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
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
    static readonly HttpClient Client = new(new HttpClientHandler
    {
        UseCookies = false, UseDefaultCredentials = false, AllowAutoRedirect = false
    });

    [DataContract]
    sealed class Release
    {
        [DataMember(Name = "tag_name")] public string? Tag { get; set; }
        [DataMember(Name = "draft")] public bool Draft { get; set; }
        [DataMember(Name = "prerelease")] public bool Preview { get; set; }
        [DataMember(Name = "assets")] public Asset[]? Assets { get; set; }
    }

    [DataContract]
    sealed class Asset
    {
        [DataMember(Name = "name")] public string? Name { get; set; }
        [DataMember(Name = "digest")] public string? Digest { get; set; }
        [DataMember(Name = "size")] public long Size { get; set; }
    }

    internal static ReleaseUpdate? Parse(Stream json, Version current)
    {
        var serializer = new DataContractJsonSerializer(typeof(Release));
        if (serializer.ReadObject(json) is not Release release) throw new InvalidDataException();
        if (release.Draft || release.Preview) return null;
        var tag = release.Tag ?? "";
        if (!Regex.IsMatch(tag, @"\Av[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z") ||
            !Version.TryParse(tag.Substring(1), out var version) || tag != $"v{version}")
            throw new InvalidDataException();
        if (version <= current) return null;
        var name = $"Antilop-Cleaner-Setup-{tag}.exe";
        var assets = release.Assets ?? throw new InvalidDataException();
        var setup = assets.FirstOrDefault(a => a?.Name == name);
        if (setup?.Digest == null || !Regex.IsMatch(setup.Digest, @"\Asha256:[0-9a-fA-F]{64}\z") ||
            setup.Size <= 0 || setup.Size > 100 * 1024 * 1024 ||
            !assets.Any(a => a?.Name == name + ".sig" && a.Size == 384))
            throw new InvalidDataException();
        return new ReleaseUpdate(tag, version, name, setup.Digest.Substring(7), setup.Size);
    }

    // Construct URLs locally and only accept HTTPS redirects to GitHub asset hosts.
    static async Task FetchAsync(string url, Stream target, long limit, CancellationToken token)
    {
        var uri = new Uri(url);
        for (int hop = 0; hop < 4; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd($"AntilopCleaner/{Current.ToString(3)}");
            using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                uri = new Uri(uri, response.Headers.Location ?? throw new InvalidDataException());
                if (uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 ||
                    uri.Host is not ("github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException();
                continue;
            }
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
            using var cancel = token.Register(response.Dispose);
            using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
            var buffer = new byte[65536];
            int count;
            while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false)) > 0)
            {
                limit -= count;
                if (limit < 0) throw new InvalidDataException();
                await target.WriteAsync(buffer, 0, count, token).ConfigureAwait(false);
            }
            return;
        }
        throw new InvalidDataException();
    }

    internal static async Task<ReleaseUpdate?> CheckAsync(CancellationToken token, Version? current = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        using var json = new MemoryStream();
        await FetchAsync($"https://api.github.com/repos/{Repo}/releases/latest", json, 2 * 1024 * 1024, timeout.Token).ConfigureAwait(false);
        json.Position = 0;
        return Parse(json, current ?? Current);
    }

    internal static async Task<byte[]> DownloadAsync(ReleaseUpdate update, string path, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        var url = $"https://github.com/{Repo}/releases/download/{update.Tag}/{update.Asset}";
        using var signature = new MemoryStream();
        await FetchAsync(url + ".sig", signature, 384, timeout.Token).ConfigureAwait(false);
        if (signature.Length != 384) throw new InvalidDataException();
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        await FetchAsync(url, file, update.Bytes, timeout.Token).ConfigureAwait(false);
        return signature.ToArray();
    }

    static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "");

    // Pin the embedded certificate and verify every byte of the signed EXE independently
    // of the machine's trust store. Hold the file open until the installer starts.
    internal static FileStream Verify(ReleaseUpdate update, string path, byte[] signature)
    {
        var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            using var sha = SHA256.Create();
            if (stream.Length != update.Bytes) throw new InvalidDataException();
            var digest = sha.ComputeHash(stream);
            if (!Hex(digest).Equals(update.Digest, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            using var embedded = X509Certificate.CreateFromSignedFile(path);
            using var cert = new X509Certificate2(embedded);
            if (Hex(sha.ComputeHash(cert.RawData)) != Signer) throw new InvalidDataException();
            using var key = cert.GetRSAPublicKey();
            if (key == null || !key.VerifyHash(digest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new InvalidDataException();
            var info = FileVersionInfo.GetVersionInfo(path);
            if (info.ProductName?.Trim() != "Antilop Cleaner" ||
                info.ProductVersion?.Trim() != update.Version.ToString()) throw new InvalidDataException();
            return stream;
        }
        catch (CryptographicException ex) { stream.Dispose(); throw new InvalidDataException("Invalid signature", ex); }
        catch { stream.Dispose(); throw; }
    }
}
