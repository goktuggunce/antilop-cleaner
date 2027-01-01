namespace AntilopCleaner.Tests;
static class Temp { public static string Create(string prefix) => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N").Substring(0, 8))).FullName; }
