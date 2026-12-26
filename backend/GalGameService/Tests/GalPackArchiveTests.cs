using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

// ============================================================================
// §12.6 剧情包携带：.galpack 导出 / 导入
// ============================================================================

public class GalPackArchiveTests
{
    [Fact]
    public void Export_ProducesManifestWithSchemaVersionAndContentHash()
    {
        var package = StoryTestData.CreatePackage();

        using var archive = OpenArchive(GalPackArchive.Export(package));

        var manifest = ReadManifest(archive);
        Assert.Equal(GalPackArchive.ArchiveSchemaVersion, manifest["schemaVersion"]!.GetValue<string>());
        Assert.Equal(
            GamePackageValidator.ComputeChecksum(package),
            manifest["contentHash"]!.GetValue<string>());
        Assert.True(manifest["createdAt"] is not null);
    }

    [Fact]
    public void Export_WithoutProgress_OmitsProgressEntry()
    {
        using var archive = OpenArchive(GalPackArchive.Export(StoryTestData.CreatePackage()));

        Assert.Null(archive.GetEntry(GalPackArchive.ProgressEntryName));
        Assert.NotNull(archive.GetEntry(GalPackArchive.PackageEntryName));
    }

    [Fact]
    public void ExportAndImport_RoundTripsPackage()
    {
        var package = StoryTestData.CreatePackage();

        var result = GalPackArchive.Import(
            new MemoryStream(GalPackArchive.Export(package)),
            overwriteProgress: false);

        Assert.True(result.Succeeded, result.Message);
        Assert.Equal(package.PackageId, result.Package!.PackageId);
        Assert.Equal(package.Scenes.Length, result.Package.Scenes.Length);
        Assert.Equal(package.Cg!.Length, result.Package.Cg!.Length);
        Assert.Equal(package.Endings!.Length, result.Package.Endings!.Length);
        Assert.Equal(package.Author, result.Package.Author);
        Assert.Equal("测试作者", result.Package.Author);
        Assert.Equal(package.Hooks, result.Package.Hooks);
    }

    [Fact]
    public void Import_WithMismatchedChecksum_IsRejected()
    {
        var bytes = TamperManifest(GalPackArchive.Export(StoryTestData.CreatePackage()), manifest =>
        {
            manifest["contentHash"] = "0000000000000000000000000000000000000000000000000000000000000000";
        });

        var result = GalPackArchive.Import(new MemoryStream(bytes), overwriteProgress: false);

        Assert.False(result.Succeeded);
        Assert.Equal(GalPackImportStatus.ChecksumMismatch, result.Status);
        Assert.Equal("GALPACK_CHECKSUM_MISMATCH", result.ErrorCode);
    }

    [Fact]
    public void Import_WithUnsupportedArchiveSchema_IsRejected()
    {
        var bytes = TamperManifest(GalPackArchive.Export(StoryTestData.CreatePackage()), manifest =>
        {
            manifest["schemaVersion"] = "2.0";
        });

        var result = GalPackArchive.Import(new MemoryStream(bytes), overwriteProgress: false);

        Assert.False(result.Succeeded);
        Assert.Equal(GalPackImportStatus.SchemaUnsupported, result.Status);
        Assert.Equal("GALPACK_SCHEMA_UNSUPPORTED", result.ErrorCode);
    }

    [Fact]
    public void Import_WithUnsupportedPackageSchema_IsRejected()
    {
        var package = StoryTestData.CreatePackage() with { SchemaVersion = "2.0" };

        var result = GalPackArchive.Import(
            new MemoryStream(GalPackArchive.Export(package)),
            overwriteProgress: false);

        Assert.False(result.Succeeded);
        Assert.Equal(GalPackImportStatus.PackageSchemaUnsupported, result.Status);
        Assert.Equal("GAME_PACKAGE_SCHEMA_UNSUPPORTED", result.ErrorCode);
    }

    [Fact]
    public void Import_WithProgressAndNoConfirmation_IsRejected()
    {
        var progress = StoryProgressSnapshot.Empty(StoryTestData.PackageId, StoryTestData.OwnerUserId) with
        {
            UnlockedCgIds = new[] { "cg-002" },
        };

        var result = GalPackArchive.Import(
            new MemoryStream(GalPackArchive.Export(StoryTestData.CreatePackage(), progress)),
            overwriteProgress: false);

        Assert.False(result.Succeeded);
        Assert.Equal(GalPackImportStatus.ProgressConfirmationRequired, result.Status);
        Assert.Equal("GALPACK_PROGRESS_CONFIRMATION_REQUIRED", result.ErrorCode);
    }

    [Fact]
    public void Import_WithProgressAndConfirmation_Succeeds()
    {
        var progress = StoryProgressSnapshot.Empty(StoryTestData.PackageId, StoryTestData.OwnerUserId) with
        {
            UnlockedCgIds = new[] { "cg-002" },
        };

        var result = GalPackArchive.Import(
            new MemoryStream(GalPackArchive.Export(StoryTestData.CreatePackage(), progress)),
            overwriteProgress: true);

        Assert.True(result.Succeeded, result.Message);
        Assert.NotNull(result.Progress);
        Assert.Equal(new[] { "cg-002" }, result.Progress!.UnlockedCgIds);
    }

    [Fact]
    public void Import_WithInvalidPackage_IsRejected()
    {
        var package = StoryTestData.CreatePackage() with
        {
            Scenes = new[] { packageScene(), packageScene() },
        };

        var result = GalPackArchive.Import(
            new MemoryStream(GalPackArchive.Export(package)),
            overwriteProgress: false);

        Assert.False(result.Succeeded);
        Assert.Equal(GalPackImportStatus.PackageInvalid, result.Status);
        Assert.Equal("GAME_PACKAGE_VALIDATION_FAILED", result.ErrorCode);
    }

    [Fact]
    public void Import_WithPathTraversalEntry_IsRejected()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("../evil.json");
            using var stream = entry.Open();
            stream.Write(Encoding.UTF8.GetBytes("{}"));
        }

        var result = GalPackArchive.Import(new MemoryStream(buffer.ToArray()), overwriteProgress: false);

        Assert.False(result.Succeeded);
        Assert.Equal(GalPackImportStatus.Malformed, result.Status);
    }

    // -----------------------------------------------------------------------

    private static Scene packageScene() => new(
        "scene-001",
        null,
        new DialogueLine[] { new("林澈", "重复的场景。", null) },
        Array.Empty<Choice>(),
        Array.Empty<KnowledgeBinding>());

    private static ZipArchive OpenArchive(byte[] bytes)
        => new(new MemoryStream(bytes), ZipArchiveMode.Read);

    private static JsonObject ReadManifest(ZipArchive archive)
    {
        var entry = archive.GetEntry(GalPackArchive.ManifestEntryName)!;
        using var stream = entry.Open();
        using var reader = new StreamReader(stream);
        return JsonNode.Parse(reader.ReadToEnd())!.AsObject();
    }

    private static byte[] TamperManifest(byte[] archiveBytes, Action<JsonObject> mutate)
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var input = new MemoryStream(archiveBytes))
        using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
        {
            foreach (var entry in zip.Entries)
            {
                using var stream = entry.Open();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                entries[entry.FullName] = buffer.ToArray();
            }
        }

        var manifest = JsonNode.Parse(Encoding.UTF8.GetString(entries[GalPackArchive.ManifestEntryName]))!.AsObject();
        mutate(manifest);
        entries[GalPackArchive.ManifestEntryName] = Encoding.UTF8.GetBytes(manifest.ToJsonString());

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in entries)
            {
                var entry = zip.CreateEntry(name);
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }

        return output.ToArray();
    }
}
