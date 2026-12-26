using System.Text.Json;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

// ============================================================================
// MongoDB 持久化的故事进度
//
// 集合：game_story_progress
//   _id = "{packageId:N}:{userId}"
// 进度与播放档案（存档槽 + 设置）存在同一份文档里，避免两次写入不一致。
// ============================================================================

/// <summary>故事进度文档。</summary>
internal sealed class StoryProgressDocument
{
    [BsonId]
    public string Id { get; set; } = string.Empty;

    public string PackageId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string SceneId { get; set; } = string.Empty;
    public int DialogueIndex { get; set; }
    public string[] ReadLines { get; set; } = [];
    public string[] VisitedScenes { get; set; } = [];
    public string[] ChosenChoices { get; set; } = [];
    public string[] Markers { get; set; } = [];
    public string[] UnlockedCgIds { get; set; } = [];
    public string[] UnlockedEndingIds { get; set; } = [];
    public bool HooksEnabled { get; set; }

    /// <summary>播放档案（存档槽 + 设置）以 JSON 存放，便于结构演进。</summary>
    public string? ProfileJson { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>MongoDB 版本的 <see cref="IStoryProgressStore"/>。</summary>
public sealed class MongoStoryProgressStore : IStoryProgressStore
{
    private const string CollectionName = "game_story_progress";

    private static readonly JsonSerializerOptions ProfileJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly IMongoCollection<StoryProgressDocument> _collection;
    private readonly ILogger<MongoStoryProgressStore>? _logger;

    public MongoStoryProgressStore(
        IConfiguration configuration,
        ILogger<MongoStoryProgressStore>? logger = null)
    {
        _logger = logger;

        var connectionString = configuration.GetConnectionString("GameDatabase")
            ?? "mongodb://127.0.0.1:5253";
        var databaseName = configuration["MongoDb:Database"]
            ?? "moonstone_galgame";

        var client = new MongoClient(connectionString);
        var database = client.GetDatabase(databaseName);
        _collection = database.GetCollection<StoryProgressDocument>(CollectionName);
    }

    public StoryProgressSnapshot Get(Guid packageId, string userId)
    {
        var document = _collection.Find(Builders<StoryProgressDocument>.Filter.Eq(d => d.Id, DocumentId(packageId, userId)))
            .FirstOrDefault();
        return document is null
            ? StoryProgressSnapshot.Empty(packageId, userId)
            : ToSnapshot(document, packageId, userId);
    }

    public StoryProgressSnapshot Apply(Guid packageId, string userId, StoryProgressUpdate update)
    {
        var current = Get(packageId, userId);

        var readLines = new HashSet<string>(current.ReadLines, StringComparer.Ordinal);
        var visitedScenes = new HashSet<string>(current.VisitedScenes, StringComparer.Ordinal);
        var chosenChoices = new HashSet<string>(current.ChosenChoices, StringComparer.Ordinal);
        var markers = new HashSet<string>(current.Markers, StringComparer.Ordinal);
        var cgIds = new HashSet<string>(current.UnlockedCgIds, StringComparer.Ordinal);
        var endingIds = new HashSet<string>(current.UnlockedEndingIds, StringComparer.Ordinal);

        var sceneId = string.IsNullOrWhiteSpace(update.SceneId) ? current.SceneId : update.SceneId!;
        var dialogueIndex = update.DialogueIndex ?? current.DialogueIndex;

        if (!string.IsNullOrWhiteSpace(update.SceneId))
        {
            visitedScenes.Add(update.SceneId!);
            if (update.DialogueIndex is >= 0)
                readLines.Add(SkipReadController.LineKey(update.SceneId!, update.DialogueIndex.Value));
        }

        if (!string.IsNullOrWhiteSpace(update.ChoiceId))
            chosenChoices.Add(update.ChoiceId!);
        if (!string.IsNullOrWhiteSpace(update.Marker))
            markers.Add(update.Marker!);
        if (!string.IsNullOrWhiteSpace(update.CgId))
            cgIds.Add(update.CgId!);
        if (!string.IsNullOrWhiteSpace(update.EndingId))
            endingIds.Add(update.EndingId!);

        var updated = current with
        {
            SceneId = sceneId,
            DialogueIndex = dialogueIndex,
            ReadLines = readLines.ToArray(),
            VisitedScenes = visitedScenes.ToArray(),
            ChosenChoices = chosenChoices.ToArray(),
            Markers = markers.ToArray(),
            UnlockedCgIds = cgIds.ToArray(),
            UnlockedEndingIds = endingIds.ToArray(),
        };

        Save(packageId, userId, updated, null);
        return updated;
    }

    public StoryProgressSnapshot Replace(Guid packageId, string userId, StoryProgressSnapshot snapshot)
    {
        var updated = snapshot with { PackageId = packageId, UserId = userId };
        Save(packageId, userId, updated, null);
        return updated;
    }

    public void SetHooksEnabled(Guid packageId, string userId, bool enabled)
    {
        var current = Get(packageId, userId);
        Save(packageId, userId, current with { HooksEnabled = enabled }, null);
    }

    public StoryPlaybackProfile GetProfile(Guid packageId, string userId)
    {
        var document = _collection.Find(Builders<StoryProgressDocument>.Filter.Eq(d => d.Id, DocumentId(packageId, userId)))
            .FirstOrDefault();
        if (document?.ProfileJson is null)
            return StoryPlaybackProfile.Empty();

        try
        {
            return JsonSerializer.Deserialize<StoryPlaybackProfile>(document.ProfileJson, ProfileJsonOptions)
                ?? StoryPlaybackProfile.Empty();
        }
        catch (JsonException exception)
        {
            _logger?.LogWarning(exception, "Unable to parse playback profile for package {PackageId}", packageId);
            return StoryPlaybackProfile.Empty();
        }
    }

    public StoryPlaybackProfile SaveProfile(Guid packageId, string userId, StoryPlaybackProfile profile)
    {
        var current = Get(packageId, userId);
        Save(packageId, userId, current, profile);
        return profile;
    }

    // -----------------------------------------------------------------------

    private void Save(
        Guid packageId,
        string userId,
        StoryProgressSnapshot snapshot,
        StoryPlaybackProfile? profile)
    {
        var filter = Builders<StoryProgressDocument>.Filter.Eq(d => d.Id, DocumentId(packageId, userId));
        var update = Builders<StoryProgressDocument>.Update
            .SetOnInsert(d => d.Id, DocumentId(packageId, userId))
            .Set(d => d.PackageId, packageId.ToString("N"))
            .Set(d => d.UserId, userId)
            .Set(d => d.SceneId, snapshot.SceneId)
            .Set(d => d.DialogueIndex, snapshot.DialogueIndex)
            .Set(d => d.ReadLines, snapshot.ReadLines.ToArray())
            .Set(d => d.VisitedScenes, snapshot.VisitedScenes.ToArray())
            .Set(d => d.ChosenChoices, snapshot.ChosenChoices.ToArray())
            .Set(d => d.Markers, snapshot.Markers.ToArray())
            .Set(d => d.UnlockedCgIds, snapshot.UnlockedCgIds.ToArray())
            .Set(d => d.UnlockedEndingIds, snapshot.UnlockedEndingIds.ToArray())
            .Set(d => d.HooksEnabled, snapshot.HooksEnabled)
            .Set(d => d.UpdatedAt, DateTimeOffset.UtcNow);

        // 播放档案（存档槽 + 播放设置）只在显式传入时才写。
        // 整文档替换会让「上报一次进度」顺手把用户存好的档案抹掉（审计 B2）。
        if (profile is not null)
        {
            update = update.Set(
                d => d.ProfileJson,
                JsonSerializer.Serialize(profile, ProfileJsonOptions));
        }

        _collection.UpdateOne(filter, update, new UpdateOptions { IsUpsert = true });
    }

    private static StoryProgressSnapshot ToSnapshot(StoryProgressDocument document, Guid packageId, string userId)
        => new(
            packageId,
            userId,
            document.SceneId,
            document.DialogueIndex,
            document.ReadLines,
            document.VisitedScenes,
            document.ChosenChoices,
            document.Markers,
            document.UnlockedCgIds,
            document.UnlockedEndingIds,
            document.HooksEnabled);

    private static string DocumentId(Guid packageId, string userId) => $"{packageId:N}:{userId}";
}
