using AntilopCleaner.App;

namespace AntilopCleaner.Tests;

public class UpdateTests
{
    static readonly Version Current = new(1, 9, 2, 0);
    static string Package(string tag) => $$"""
        {"tag_name":"{{tag}}","assets":[
          {"name":"Antilop-Cleaner-Setup-{{tag}}.exe","digest":"sha256:{{new string('a',64)}}","size":2262048},
          {"name":"Antilop-Cleaner-Setup-{{tag}}.exe.sig","size":384}]}
        """;

    static ReleaseUpdate? Parse(string response, Version current)
    {
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(response));
        return ReleaseClient.Parse(stream, current);
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("prerelease")]
    public void SkipUnpublishedVersions(string flag) =>
        Assert.Null(Parse(Package("v1.10.0").Insert(1, $"\"{flag}\":true,"), Current));

    [Theory]
    [InlineData("v1.9.2")]
    [InlineData("v1.9.0")]
    [InlineData("v1.9.1")]
    [InlineData("v1.8.9")]
    public void NoDowngradeOrSameVersion(string tag) =>
        Assert.Null(Parse(Package(tag), Current));

    [Fact]
    public void MinorVersionsAreComparedNumerically()
    {
        var release = Parse(Package("v1.10.0"), Current);
        Assert.Equal(new Version(1, 10, 0), release!.Version);
        Assert.Equal("Antilop-Cleaner-Setup-v1.10.0.exe", release.Asset);
    }

    [Theory]
    [InlineData("v1.10.0-rc1")]
    [InlineData("v1.10")]
    [InlineData("v1.10.0 --help")]
    [InlineData("")]
    public void RejectUnexpectedTag(string tag) =>
        Assert.Throws<InvalidDataException>(() => Parse(Package(tag), Current));

    [Theory]
    [InlineData("Setup-v1.10.0", "Setup-v1.8.0")]
    [InlineData(".exe.sig", ".exe.txt")]
    [InlineData("384", "383")]
    [InlineData("sha256:", "")]
    [InlineData("2262048", "0")]
    [InlineData("2262048", "500000000")]
    [InlineData("Setup-", "Other-")]
    public void RejectInvalidMetadata(string original, string replacement) =>
        Assert.Throws<InvalidDataException>(() => Parse(Package("v1.10.0").Replace(original, replacement), Current));

    [Fact]
    public void RejectUnsignedPackageEvenWithCorrectDigest()
    {
        var file = Path.GetTempFileName();
        try
        {
            var info = Parse(Package("v1.10.0"), Current)!;
            var empty = info with { Bytes = 0, Digest = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855" };
            Assert.Throws<InvalidDataException>(() => ReleaseClient.Verify(empty, file, new byte[384]));
        }
        finally { File.Delete(file); }
    }
}
