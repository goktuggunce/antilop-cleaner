using AntilopCleaner.App;

namespace AntilopCleaner.Tests;

public class UpdateTests
{
    static readonly Version Current = new(1, 9, 1, 0);
    static string Package(string tag) =>
        $"{tag}\nAntilop-Cleaner-Setup-{tag}.exe\tsha256:{new string('a', 64)}\t2262048\n";

    [Theory]
    [InlineData("v1.9.0")]
    [InlineData("v1.9.1")]
    [InlineData("1.8.9")]
    public void NoDowngradeOrSameVersion(string tag) =>
        Assert.Null(ReleaseClient.Parse(Package(tag), Current));

    [Fact]
    public void MinorVersionsAreComparedNumerically()
    {
        var release = ReleaseClient.Parse(Package("v1.10.0"), Current);
        Assert.Equal(new Version(1, 10, 0), release!.Version);
        Assert.Equal("Antilop-Cleaner-Setup-v1.10.0.exe", release.Asset);
    }

    [Theory]
    [InlineData("v1.10.0-rc1")]
    [InlineData("v1.10")]
    [InlineData("v1.10.0 --help")]
    [InlineData("")]
    public void RejectUnexpectedTag(string tag) =>
        Assert.Throws<InvalidDataException>(() => ReleaseClient.Parse(Package(tag), Current));

    [Theory]
    [InlineData("Setup-v1.10.0", "Setup-v1.8.0")]
    [InlineData("sha256:", "")]
    [InlineData("2262048", "0")]
    [InlineData("2262048", "500000000")]
    [InlineData("Setup-", "Other-")]
    public void RejectInvalidMetadata(string original, string replacement) =>
        Assert.Throws<InvalidDataException>(() => ReleaseClient.Parse(Package("v1.10.0").Replace(original, replacement), Current));

    [Fact]
    public void RejectUnsignedPackageEvenWithCorrectDigest()
    {
        var file = Path.GetTempFileName();
        try
        {
            var info = ReleaseClient.Parse(Package("v1.10.0"), Current)!;
            var empty = info with { Bytes = 0, Digest = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855" };
            Assert.Throws<InvalidDataException>(() => ReleaseClient.Verify(empty, file));
        }
        finally { File.Delete(file); }
    }
}
