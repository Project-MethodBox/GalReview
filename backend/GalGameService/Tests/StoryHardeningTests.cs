using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

// ============================================================================
// 集成阶段修正的回归用例（独立审计 B2 / I7 / m2）
// ============================================================================

public sealed class StoryHardeningTests : IDisposable
{
    private readonly StoryTestHost _host;

    public StoryHardeningTests() => _host = new StoryTestHost();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task PostProgress_WithCgIdOutsideThePackage_IsRejected()
    {
        var client = _host.CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-001", dialogueIndex = 0, cgId = "cg-not-in-package" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("VALIDATION_ERROR", body.GetProperty("error").GetProperty("code").GetString());
    }

    [Fact]
    public async Task PostProgress_WithEndingIdOutsideThePackage_IsRejected()
    {
        var client = _host.CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-001", dialogueIndex = 0, endingId = "ending-not-in-package" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostProgress_WithUnknownScene_IsRejected()
    {
        var client = _host.CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-not-in-package", dialogueIndex = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostProgress_WithDialogueIndexBeyondTheScene_IsRejected()
    {
        var client = _host.CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-001", dialogueIndex = 9999 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostProgress_WithValidPayload_StillSucceeds()
    {
        var client = _host.CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync(
            "/api/v1/game-packages/" + StoryTestData.PackageId + "/progress",
            new { sceneId = "scene-001", dialogueIndex = 0 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
