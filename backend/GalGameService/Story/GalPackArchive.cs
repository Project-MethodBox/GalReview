using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;

// ============================================================================
// §12.6 剧情包携带：.galpack（zip）导出与导入
//
// 归档结构：
//   package.json    完整游戏包（规范 JSON）
//   rubric.json     可选评分细则
//   progress.json   可选进度
//   manifest.json   归档 schema 版本 + 内容哈希 + 创建时间
//
// 导入先校验 schema 与内容哈希，再校验包结构；带进度导入必须显式确认覆盖。
// ============================================================================

/// <summary>.galpack 归档清单。</summary>
public sealed record GalPackManifest(
    string SchemaVersion,
    string PackageSchemaVersion,
    Guid PackageId,
    string ContentHash,
    DateTimeOffset CreatedAt,
    bool IncludesProgress,
    bool IncludesRubric);

/// <summary>导入结果状态。</summary>
public enum GalPackImportStatus
{
    Ok,
    ChecksumMismatch,
    SchemaUnsupported,
    PackageSchemaUnsupported,
    PackageInvalid,
    ProgressConfirmationRequired,
    Malformed,
}

/// <summary>导入结果。</summary>
public sealed record GalPackImportResult(
    GalPackImportStatus Status,
    string? ErrorCode,
    string? Message,
    GamePackage? Package = null,
    GalPackManifest? Manifest = null,
    StoryProgressSnapshot? Progress = null,
    ValidationResult? Validation = null)
{
    /// <summary>导入是否成功。</summary>
    public bool Succeeded => Status == GalPackImportStatus.Ok;
}

/// <summary>.galpack 归档读写。</summary>
public static class GalPackArchive
{
    /// <summary>归档格式版本。</summary>
    public const string ArchiveSchemaVersion = "1.0";

    public const string PackageEntryName = "package.json";
    public const string RubricEntryName = "rubric.json";
    public const string ProgressEntryName = "progress.json";
    public const string ManifestEntryName = "manifest.json";

    static GalPackArchive()
    {
        ArchiveJsonOptions.Converters.Add(new JsonStringEnumConverter());
    }

    /// <summary>归档解压后的总大小上限（防解压炸弹）。</summary>
    public const long MaxUncompressedBytes = 32L * 1024 * 1024;

    /// <summary>归档条目数上限。</summary>
    public const int MaxEntries = 64;

    // 必须与 GamePackageValidator.CanonicalJsonOptions 保持一致：
    // 规范 JSON 里枚举是字符串，缺了枚举转换器会导致反序列化失败。
    private static readonly JsonSerializerOptions ArchiveJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    // ========================================================================
    // 导出
    // ========================================================================

    /// <summary>导出 .galpack 归档字节。</summary>
    public static byte[] Export(
        GamePackage package,
        StoryProgressSnapshot? progress = null,
        JsonElement? rubric = null,
        DateTimeOffset? createdAt = null)
    {
        ArgumentNullException.ThrowIfNull(package);

        var packageJson = GamePackageValidator.SerializeCanonical(package);
        var manifest = new GalPackManifest(
            ArchiveSchemaVersion,
            package.SchemaVersion,
            package.PackageId,
            GamePackageValidator.ComputeChecksum(package),
            createdAt ?? DateTimeOffset.UtcNow,
            progress is not null,
            rubric is not null);

        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, PackageEntryName, packageJson);
            WriteEntry(archive, ManifestEntryName, JsonSerializer.Serialize(manifest, ArchiveJsonOptions));

            if (rubric is not null)
                WriteEntry(archive, RubricEntryName, rubric.Value.GetRawText());

            if (progress is not null)
                WriteEntry(archive, ProgressEntryName, JsonSerializer.Serialize(progress, ArchiveJsonOptions));
        }

        return buffer.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
        writer.Write(content);
    }

    // ========================================================================
    // 导入
    // ========================================================================

    /// <summary>
    /// 导入 .galpack。先校验归档 schema 与内容哈希，再校验包结构。
    /// 带进度且未显式确认覆盖时返回 ProgressConfirmationRequired。
    /// </summary>
    public static GalPackImportResult Import(Stream archive, bool overwriteProgress)
    {
        ArgumentNullException.ThrowIfNull(archive);

        Dictionary<string, byte[]> entries;
        try
        {
            entries = ReadEntries(archive);
        }
        catch (InvalidDataException exception)
        {
            return new GalPackImportResult(
                GalPackImportStatus.Malformed,
                "GALPACK_MALFORMED",
                exception.Message);
        }

        if (!entries.TryGetValue(ManifestEntryName, out var manifestBytes))
            return Malformed("归档缺少 manifest.json。");
        if (!entries.TryGetValue(PackageEntryName, out var packageBytes))
            return Malformed("归档缺少 package.json。");

        GalPackManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<GalPackManifest>(manifestBytes, ArchiveJsonOptions);
        }
        catch (JsonException)
        {
            return Malformed("manifest.json 不是合法 JSON。");
        }

        if (manifest is null)
            return Malformed("manifest.json 内容为空。");

        if (!string.Equals(manifest.SchemaVersion, ArchiveSchemaVersion, StringComparison.Ordinal))
            return new GalPackImportResult(
                GalPackImportStatus.SchemaUnsupported,
                "GALPACK_SCHEMA_UNSUPPORTED",
                $"不支持的归档版本：{manifest.SchemaVersion}。");

        GamePackage? package;
        try
        {
            package = JsonSerializer.Deserialize<GamePackage>(packageBytes, ArchiveJsonOptions);
        }
        catch (JsonException)
        {
            return Malformed("package.json 不是合法 JSON。");
        }

        if (package is null)
            return Malformed("package.json 内容为空。");

        if (!string.Equals(package.SchemaVersion, "1.0", StringComparison.Ordinal))
            return new GalPackImportResult(
                GalPackImportStatus.PackageSchemaUnsupported,
                "GAME_PACKAGE_SCHEMA_UNSUPPORTED",
                $"不支持的游戏包版本：{package.SchemaVersion}。");

        var actualHash = GamePackageValidator.ComputeChecksum(package);
        if (!string.Equals(actualHash, manifest.ContentHash, StringComparison.OrdinalIgnoreCase))
            return new GalPackImportResult(
                GalPackImportStatus.ChecksumMismatch,
                "GALPACK_CHECKSUM_MISMATCH",
                "归档内容哈希与清单不一致，已拒绝导入。",
                Package: package,
                Manifest: manifest);

        var validation = new GamePackageValidator().Validate(package);
        if (!validation.Valid)
            return new GalPackImportResult(
                GalPackImportStatus.PackageInvalid,
                "GAME_PACKAGE_VALIDATION_FAILED",
                "游戏包未通过校验。",
                Package: package,
                Manifest: manifest,
                Validation: validation);

        StoryProgressSnapshot? progress = null;
        if (entries.TryGetValue(ProgressEntryName, out var progressBytes))
        {
            try
            {
                progress = JsonSerializer.Deserialize<StoryProgressSnapshot>(progressBytes, ArchiveJsonOptions);
            }
            catch (JsonException)
            {
                return Malformed("progress.json 不是合法 JSON。");
            }

            if (progress is not null && !overwriteProgress)
                return new GalPackImportResult(
                    GalPackImportStatus.ProgressConfirmationRequired,
                    "GALPACK_PROGRESS_CONFIRMATION_REQUIRED",
                    "归档携带进度，导入需要显式确认覆盖进度。",
                    Package: package,
                    Manifest: manifest,
                    Validation: validation,
                    Progress: progress);
        }

        return new GalPackImportResult(
            GalPackImportStatus.Ok,
            null,
            null,
            Package: package,
            Manifest: manifest,
            Validation: validation,
            Progress: progress);
    }

    private static GalPackImportResult Malformed(string message)
        => new(GalPackImportStatus.Malformed, "GALPACK_MALFORMED", message);

    private static Dictionary<string, byte[]> ReadEntries(Stream archive)
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > MaxEntries)
            throw new InvalidDataException("归档条目过多。");

        long total = 0;
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName;
            if (string.IsNullOrWhiteSpace(name))
                continue;
            if (name.StartsWith('/') || name.Contains("..", StringComparison.Ordinal)
                || name.Contains('\\'))
                throw new InvalidDataException("归档包含非法路径。");

            // 盘符（`C:/x`）与 UNC（`//server/share`）同样是越界路径，显式拒绝。
            if (name.Length >= 2 && char.IsLetter(name[0]) && name[1] == ':')
                throw new InvalidDataException("归档包含非法路径。");

            // 符号链接条目不落盘也不解压，只拒绝，避免日后有人改成落盘时形成穿越。
            if ((entry.ExternalAttributes & 0x40000000) != 0 || name.EndsWith('/'))
            {
                if ((entry.ExternalAttributes & 0x40000000) != 0)
                    throw new InvalidDataException("归档包含符号链接条目。");
            }

            total += entry.Length;
            if (total > MaxUncompressedBytes)
                throw new InvalidDataException("归档解压后体积超过上限。");

            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            entries[name] = buffer.ToArray();
        }

        return entries;
    }
}
