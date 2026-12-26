using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

// ============================================================================
// §12 故事端点的 HTTP 行为
//
// 这里用一个独立的 TestServer 承载故事端点（而不是依赖 Program.cs 的装配），
// 这样端点行为可以被完整验证，同时不需要改动 Program.cs。
// ============================================================================

public class StoryEndpointsTests : IDisposable
{
    private readonly StoryTestHost _host;

    public StoryEndpointsTests() => _host = new StoryTestHost();

    public void Dispose() => _host.Dispose();

    // ========================================================================
    // 画廊与进度
    // ========================================================================

    [Fact]
    public async Task GetGallery_WithoutUserId_Returns401()
    {
        var response = await _host.Client.GetAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/gallery");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("AUTH_REQUIRED", await ReadErrorCode(response));
    }

    [Fact]
    public async Task GetGallery_ReturnsCgAndEndings_LockedByDefault()
    {
        var response = await _host.CreateAuthenticatedClient().GetAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/gallery");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        // 统一成功信封（契约 §2.3）：画廊数据在 data 字段内。
        var data = body.GetProperty("data");
        var cg = data.GetProperty("cg");
        Assert.Equal(2, cg.GetArrayLength());
        Assert.All(cg.EnumerateArray(), item => Assert.False(item.GetProperty("unlocked").GetBoolean()));
        Assert.Single(data.GetProperty("endings").EnumerateArray());
    }

    [Fact]
    public async Task PostProgress_ExplicitUnlock_IsIdempotent()
    {
        var client = _host.CreateAuthenticatedClient();
        var body = new { sceneId = "scene-001", dialogueIndex = 0, cgId = "cg-002" };

        var first = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress", body);
        var second = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress", body);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);

        var gallery = await client.GetFromJsonAsync<JsonElement>(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/gallery");
        var cg002 = gallery.GetProperty("data").GetProperty("cg").EnumerateArray()
            .Single(item => item.GetProperty("cgId").GetString() == "cg-002");
        Assert.True(cg002.GetProperty("unlocked").GetBoolean());

        var progress = await client.GetFromJsonAsync<JsonElement>(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress");
        Assert.Single(progress.GetProperty("data").GetProperty("unlockedCgIds").EnumerateArray());
    }

    [Fact]
    public async Task PostProgress_ConditionBasedUnlock_MarksGalleryEntryUnlocked()
    {
        var client = _host.CreateAuthenticatedClient();

        await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-002", dialogueIndex = 0 });

        var gallery = await client.GetFromJsonAsync<JsonElement>(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/gallery");
        var cg001 = gallery.GetProperty("data").GetProperty("cg").EnumerateArray()
            .Single(item => item.GetProperty("cgId").GetString() == "cg-001");
        Assert.True(cg001.GetProperty("unlocked").GetBoolean());
    }

    [Fact]
    public async Task PostProgress_ForOtherUser_Returns404()
    {
        var client = _host.CreateAuthenticatedClient(StoryTestData.OtherUserId);

        var response = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-001", dialogueIndex = 0 });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ========================================================================
    // 导出 / 导入
    // ========================================================================

    [Fact]
    public async Task ExportPackage_ReturnsGalpackAttachment()
    {
        var response = await _host.CreateAuthenticatedClient().PostAsJsonAsync(
            "/api/v1/game-packages/exports",
            new { packageId = StoryTestData.PackageId, includeProgress = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Contains(".galpack", response.Content.Headers.ContentDisposition?.FileName ?? string.Empty);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        using var archive = new System.IO.Compression.ZipArchive(
            new MemoryStream(bytes), System.IO.Compression.ZipArchiveMode.Read);
        Assert.NotNull(archive.GetEntry("package.json"));
        Assert.NotNull(archive.GetEntry("manifest.json"));
        Assert.NotNull(archive.GetEntry("progress.json"));
    }

    [Fact]
    public async Task ImportPackage_WithChecksumMismatch_Returns409()
    {
        var archive = TamperManifest(GalPackArchive.Export(StoryTestData.CreatePackage()), manifest =>
        {
            manifest["contentHash"] = "0000000000000000000000000000000000000000000000000000000000000000";
        });

        var response = await _host.CreateAuthenticatedClient().PostAsync(
            "/api/v1/game-packages/imports", BuildMultipart(archive));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("GALPACK_CHECKSUM_MISMATCH", await ReadErrorCode(response));
    }

    [Fact]
    public async Task ImportPackage_WithUnsupportedSchema_Returns422()
    {
        var archive = TamperManifest(GalPackArchive.Export(StoryTestData.CreatePackage()), manifest =>
        {
            manifest["schemaVersion"] = "2.0";
        });

        var response = await _host.CreateAuthenticatedClient().PostAsync(
            "/api/v1/game-packages/imports", BuildMultipart(archive));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("GALPACK_SCHEMA_UNSUPPORTED", await ReadErrorCode(response));
    }

    [Fact]
    public async Task ImportPackage_WithProgressAndNoConfirmation_Returns409()
    {
        var progress = StoryProgressSnapshot.Empty(StoryTestData.PackageId, StoryTestData.OwnerUserId);
        var archive = GalPackArchive.Export(StoryTestData.CreatePackage(), progress);

        var response = await _host.CreateAuthenticatedClient().PostAsync(
            "/api/v1/game-packages/imports", BuildMultipart(archive));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("GALPACK_PROGRESS_CONFIRMATION_REQUIRED", await ReadErrorCode(response));
    }

    [Fact]
    public async Task ImportPackage_Success_MarksUnreviewedAndKeepsHooksDisabled()
    {
        var archive = GalPackArchive.Export(StoryTestData.CreatePackage());

        var response = await _host.CreateAuthenticatedClient().PostAsync(
            "/api/v1/game-packages/imports", BuildMultipart(archive));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var stored = _host.Store.GetPackage(StoryTestData.PackageId);
        Assert.NotNull(stored);
        Assert.True(stored!.Unreviewed);
        Assert.Equal("测试作者", stored.Author);
        Assert.False(_host.ProgressStore.Get(StoryTestData.PackageId, StoryTestData.OwnerUserId).HooksEnabled);
    }

    [Fact]
    public async Task ImportPackage_WithProgressAndConfirmation_ImportsProgress()
    {
        var progress = StoryProgressSnapshot.Empty(StoryTestData.PackageId, StoryTestData.OwnerUserId) with
        {
            UnlockedCgIds = new[] { "cg-002" },
        };
        var archive = GalPackArchive.Export(StoryTestData.CreatePackage(), progress);

        var response = await _host.CreateAuthenticatedClient().PostAsync(
            "/api/v1/game-packages/imports", BuildMultipart(archive, overwriteProgress: true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var imported = _host.ProgressStore.Get(StoryTestData.PackageId, StoryTestData.OwnerUserId);
        Assert.Equal(new[] { "cg-002" }, imported.UnlockedCgIds);
    }

    // ========================================================================
    // 预览 / 多语言 / 章节 / 存档 / 钩子 / 语音
    // ========================================================================

    [Fact]
    public async Task PostPreview_EditDialogueText_Revalidates()
    {
        var client = _host.CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/preview",
            new
            {
                edits = new[]
                {
                    new { sceneId = "scene-001", dialogueIndex = 0, text = "改过的第一句。" },
                },
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(body.GetProperty("data").GetProperty("validation").GetProperty("valid").GetBoolean());

        var stored = _host.Store.GetPackage(StoryTestData.PackageId)!;
        Assert.Equal("改过的第一句。", stored.Scenes[0].Dialogue[0].Text);
    }

    [Fact]
    public async Task PostPreview_EditBreakingValidation_Returns422()
    {
        var response = await _host.CreateAuthenticatedClient().PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/preview",
            new
            {
                edits = new[]
                {
                    new { sceneId = "scene-001", dialogueIndex = 0, text = "" },
                },
            });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("GAME_PACKAGE_VALIDATION_FAILED", await ReadErrorCode(response));
    }

    [Fact]
    public async Task GetI18n_ReturnsPerLocaleCompletion()
    {
        var response = await _host.CreateAuthenticatedClient().GetAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/i18n");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var locales = body.GetProperty("data").GetProperty("locales");
        var en = locales.EnumerateArray().Single(item => item.GetProperty("locale").GetString() == "en");
        Assert.Equal(2, en.GetProperty("translatedKeys").GetInt32());
        Assert.True(en.GetProperty("completionPercent").GetDouble() > 0);
    }

    [Fact]
    public async Task GetChapters_MarksReadSceneAsReplayable()
    {
        var client = _host.CreateAuthenticatedClient();
        await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-001", dialogueIndex = 0 });

        var response = await client.GetAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/chapters");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var chapters = body.GetProperty("data").GetProperty("chapters");
        var first = chapters.EnumerateArray().First();
        Assert.True(first.GetProperty("read").GetBoolean());
        Assert.True(first.GetProperty("replayable").GetBoolean());
    }

    [Fact]
    public async Task GetPlayback_ReturnsThreeSlotsAndDefaultSettings()
    {
        var response = await _host.CreateAuthenticatedClient().GetAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/playback");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3, body.GetProperty("data").GetProperty("slotCount").GetInt32());
        Assert.Equal(
            30,
            body.GetProperty("data").GetProperty("settings").GetProperty("textSpeedCps").GetInt32());
    }

    [Fact]
    public async Task PutPlayback_SavesSlotAndSettings()
    {
        var client = _host.CreateAuthenticatedClient();

        var response = await client.PutAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/playback",
            new
            {
                slots = new[]
                {
                    new { slot = 1, sceneId = "scene-001", sceneTitle = "开篇", firstDialogueText = "第一句。", score = 2 },
                },
                settings = new { textSpeedCps = 60, typewriterEnabled = false, forbidSkippingUnread = false },
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var slot = body.GetProperty("data").GetProperty("slots").EnumerateArray().First();
        Assert.Equal("开篇", slot.GetProperty("sceneTitle").GetString());
        Assert.Equal(
            60,
            body.GetProperty("data").GetProperty("settings").GetProperty("textSpeedCps").GetInt32());
    }

    [Fact]
    public async Task PostHooks_EnablesHooksForUser()
    {
        var response = await _host.CreateAuthenticatedClient().PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/hooks",
            new { enabled = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(_host.ProgressStore.Get(StoryTestData.PackageId, StoryTestData.OwnerUserId).HooksEnabled);
    }

    [Fact]
    public async Task PostVoiceRetry_SynthesizesSingleLine()
    {
        var response = await _host.CreateAuthenticatedClient().PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/voice/retry",
            new { sceneId = "scene-003", dialogueIndex = 0, includeNarration = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("voice-002-000", body.GetProperty("data").GetProperty("assetId").GetString());
    }

    // ========================================================================
    // 辅助
    // ========================================================================

    private static async Task<string?> ReadErrorCode(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("error").GetProperty("code").GetString();
    }

    private static MultipartFormDataContent BuildMultipart(byte[] archive, bool overwriteProgress = false)
    {
        var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(archive);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
        content.Add(fileContent, "file", "story.galpack");
        if (overwriteProgress)
            content.Add(new StringContent("true"), "overwriteProgress");
        return content;
    }

    private static byte[] TamperManifest(byte[] archiveBytes, Action<JsonObject> mutate)
    {
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var input = new MemoryStream(archiveBytes))
        using (var zip = new System.IO.Compression.ZipArchive(
            input, System.IO.Compression.ZipArchiveMode.Read))
        {
            foreach (var entry in zip.Entries)
            {
                using var stream = entry.Open();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                entries[entry.FullName] = buffer.ToArray();
            }
        }

        var manifest = JsonNode.Parse(
            System.Text.Encoding.UTF8.GetString(entries[GalPackArchive.ManifestEntryName]))!.AsObject();
        mutate(manifest);
        entries[GalPackArchive.ManifestEntryName] = System.Text.Encoding.UTF8.GetBytes(manifest.ToJsonString());

        using var output = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(
            output, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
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

/// <summary>承载故事端点的独立测试宿主。</summary>
internal sealed class StoryTestHost : IDisposable
{
    private readonly TestServer _server;

    public HttpClient Client { get; }
    public IGameStore Store { get; }
    public IStoryProgressStore ProgressStore { get; }

    public StoryTestHost(GamePackage? package = null)
    {
        var stored = package ?? StoryTestData.CreatePackage();
        var store = new InMemoryGameStore();
        var checksum = GamePackageValidator.ComputeChecksum(stored);
        var manifest = new GamePackageManifest(
            stored.PackageId,
            stored.SchemaVersion,
            stored.GeneratorVersion,
            stored.ReviewPlanId,
            stored.SnapshotVersion,
            stored.EntrySceneId,
            stored.Scenes.Length,
            checksum,
            "/api/v1/game-packages/" + stored.PackageId + "/content",
            StoryTestData.OwnerUserId,
            DateTimeOffset.UtcNow);
        store.SavePackage(stored, manifest, StoryTestData.OwnerUserId);

        var progressStore = new InMemoryStoryProgressStore();

#pragma warning disable ASPDEPR004, ASPDEPR008
        var builder = new WebHostBuilder()
            .ConfigureServices(services =>
            {
                services.AddLogging();
                services.AddRouting();
                services.AddSingleton<IGameStore>(store);
                services.AddSingleton<IStoryProgressStore>(progressStore);
                services.AddSingleton<GamePackageValidator>();
                services.AddSingleton<ITtsClient>(new StubTtsClient());
                services.AddSingleton(new VoiceSynthesisOptions { Enabled = true, ApiKey = "test" });
                services.AddSingleton<PackageVoiceService>();
            })
            .Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints =>
                    endpoints.MapStoryEndpoints(StoryTestData.GatewayKey, progressStore));
            });

        _server = new TestServer(builder);
#pragma warning restore ASPDEPR004, ASPDEPR008
        Client = _server.CreateClient();
        Store = store;
        ProgressStore = progressStore;
    }

    public HttpClient CreateAuthenticatedClient(string userId = StoryTestData.OwnerUserId)
    {
        var client = _server.CreateClient();
        client.DefaultRequestHeaders.Add("X-Gateway-Key", StoryTestData.GatewayKey);
        client.DefaultRequestHeaders.Add("X-User-Id", userId);
        return client;
    }

    public void Dispose() => _server.Dispose();

    private sealed class StubTtsClient : ITtsClient
    {
        public bool IsEnabled => true;
        public string ModelName => "mimo-v2.5-tts";

        public Task<SynthesizedAudio> SynthesizeAsync(
            string text,
            string voice,
            string context,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new SynthesizedAudio([82, 73, 70, 70], "audio/wav"));
    }
}
