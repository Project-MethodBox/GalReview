// ============================================================================
// §12 S7 故事回响引擎：HTTP 端点
//
// 冻结的四个端点：
//   GET  /api/v1/game-packages/{packageId}/gallery    CG / 结局画廊
//   POST /api/v1/game-packages/{packageId}/progress   播放进度与解锁上报
//   POST /api/v1/game-packages/exports                导出 .galpack
//   POST /api/v1/game-packages/imports                导入 .galpack
//
// 为 §12.2 / §12.5 / §12.7 / §12.8 / §12.9 / §12.10 补充的端点：
//   GET  /api/v1/game-packages/{packageId}/preview     预览（场景列表）
//   POST /api/v1/game-packages/{packageId}/preview     轻编辑 + 重新校验
//   GET  /api/v1/game-packages/{packageId}/i18n        各语言翻译完成度
//   GET  /api/v1/game-packages/{packageId}/chapters    章节选择（已读场景可回看）
//   GET  /api/v1/game-packages/{packageId}/playback    存档槽 + 播放设置
//   PUT  /api/v1/game-packages/{packageId}/playback    保存存档槽 / 设置
//   POST /api/v1/game-packages/{packageId}/hooks       钩子启用确认
//   POST /api/v1/game-packages/{packageId}/voice/retry 重试合成此句
// ============================================================================

public static class StoryEndpoints
{
    public static void MapStoryEndpoints(
        this IEndpointRouteBuilder endpoints,
        string gatewayKey,
        IStoryProgressStore? progressStore = null)
    {
        // 进度存储：优先使用注入的实例，其次取 DI 注册的，最后回退到进程内实现。
        // 生产环境由 Program.cs 注册 MongoStoryProgressStore，未注册时功能仍可用但不落盘。
        var store = progressStore
            ?? endpoints.ServiceProvider.GetService<IStoryProgressStore>()
            ?? new InMemoryStoryProgressStore();
        var validator = endpoints.ServiceProvider.GetService<GamePackageValidator>()
            ?? new GamePackageValidator();

        // -------------------------------------------------------------------
        // 画廊：解锁状态来自进度表
        // -------------------------------------------------------------------
        endpoints.MapGet("/api/v1/game-packages/{packageId}/gallery", (
            string packageId,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var progress = store.Get(id, userId);
            var gallery = StoryGallery.Build(package, progress);
            // 统一成功信封（契约 §2.3）：不能因为是新端点就绕过信封。
            return Results.Ok(ApiSuccess.Create(
                new { cg = gallery.Cg, endings = gallery.Endings },
                c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 进度上报：幂等，重复上报不会重复解锁
        // -------------------------------------------------------------------
        endpoints.MapPost("/api/v1/game-packages/{packageId}/progress", (
            string packageId,
            StoryProgressRequest request,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            // 上报内容必须落在包内：客户端不能凭空上报一个包内不存在的 CG 或结局
            // 来解锁画廊（审计 I7）。
            if (!string.IsNullOrWhiteSpace(request.SceneId))
            {
                var scene = Array.Find(
                    package.Scenes ?? Array.Empty<Scene>(),
                    item => item is not null && string.Equals(item.SceneId, request.SceneId, StringComparison.Ordinal));
                if (scene is null)
                    return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "sceneId 不在游戏包内。");
                if (request.DialogueIndex < 0 || request.DialogueIndex >= (scene.Dialogue?.Length ?? 0))
                    return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "dialogueIndex 超出该场景的对话范围。");
            }

            if (!string.IsNullOrWhiteSpace(request.CgId) &&
                (package.Cg is null || Array.TrueForAll(package.Cg, cg => !string.Equals(cg.CgId, request.CgId, StringComparison.Ordinal))))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "cgId 不在游戏包内。");

            if (!string.IsNullOrWhiteSpace(request.EndingId) &&
                (package.Endings is null || Array.TrueForAll(package.Endings, ending => !string.Equals(ending.EndingId, request.EndingId, StringComparison.Ordinal))))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "endingId 不在游戏包内。");

            var update = new StoryProgressUpdate(
                request.SceneId,
                request.DialogueIndex,
                request.CgId,
                request.EndingId,
                request.Marker,
                request.ChoiceId);
            var progress = store.Apply(id, userId, update);

            return Results.Ok(ApiSuccess.Create(new
            {
                packageId = id,
                sceneId = progress.SceneId,
                dialogueIndex = progress.DialogueIndex,
                readLines = progress.ReadLines,
                markers = progress.Markers,
                unlockedCgIds = progress.UnlockedCgIds,
                unlockedEndingIds = progress.UnlockedEndingIds,
            }, c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 进度读取（播放器启动时恢复现场）
        // -------------------------------------------------------------------
        endpoints.MapGet("/api/v1/game-packages/{packageId}/progress", (
            string packageId,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var progress = store.Get(id, userId);
            return Results.Ok(ApiSuccess.Create(new
            {
                packageId = id,
                sceneId = progress.SceneId,
                dialogueIndex = progress.DialogueIndex,
                readLines = progress.ReadLines,
                visitedScenes = progress.VisitedScenes,
                chosenChoices = progress.ChosenChoices,
                markers = progress.Markers,
                unlockedCgIds = progress.UnlockedCgIds,
                unlockedEndingIds = progress.UnlockedEndingIds,
                hooksEnabled = progress.HooksEnabled,
            }, c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 导出 .galpack
        // -------------------------------------------------------------------
        endpoints.MapPost("/api/v1/game-packages/exports", (
            GalPackExportRequest request,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (request.PackageId == Guid.Empty)
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 不能为空。");

            var package = LoadOwnedPackage(gameStore, request.PackageId, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var progress = request.IncludeProgress
                ? store.Get(request.PackageId, userId)
                : null;
            var bytes = GalPackArchive.Export(package, progress, request.Rubric);
            return Results.File(bytes, "application/zip", request.PackageId + ".galpack");
        });

        // -------------------------------------------------------------------
        // 导入 .galpack（multipart）
        // -------------------------------------------------------------------
        endpoints.MapPost("/api/v1/game-packages/imports", async (
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!c.Request.HasFormContentType)
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "请以 multipart/form-data 上传 .galpack 文件。");

            IFormCollection form;
            try
            {
                form = await c.Request.ReadFormAsync(c.RequestAborted);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException)
            {
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "上传内容无法解析。");
            }

            var file = form.Files.FirstOrDefault();
            if (file is null || file.Length == 0)
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "缺少 .galpack 文件。");

            var overwriteProgress = ParseBool(form["overwriteProgress"].FirstOrDefault());

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, c.RequestAborted);
            buffer.Position = 0;

            var result = GalPackArchive.Import(buffer, overwriteProgress);
            switch (result.Status)
            {
                case GalPackImportStatus.Malformed:
                    return GalGameHttp.Failure(c, 422, result.ErrorCode ?? "GALPACK_MALFORMED", result.Message ?? "归档无法解析。");
                case GalPackImportStatus.SchemaUnsupported:
                    return GalGameHttp.Failure(c, 422, result.ErrorCode ?? "GALPACK_SCHEMA_UNSUPPORTED", result.Message ?? "不支持的归档版本。");
                case GalPackImportStatus.PackageSchemaUnsupported:
                    return GalGameHttp.Failure(c, 422, result.ErrorCode ?? "GAME_PACKAGE_SCHEMA_UNSUPPORTED", result.Message ?? "不支持的游戏包版本。");
                case GalPackImportStatus.ChecksumMismatch:
                    return GalGameHttp.Failure(c, 409, result.ErrorCode ?? "GALPACK_CHECKSUM_MISMATCH", result.Message ?? "归档内容哈希不一致。");
                case GalPackImportStatus.PackageInvalid:
                    return GalGameHttp.Failure(c, 422, result.ErrorCode ?? "GAME_PACKAGE_VALIDATION_FAILED", result.Message ?? "游戏包未通过校验。");
                case GalPackImportStatus.ProgressConfirmationRequired:
                    return GalGameHttp.Failure(c, 409, result.ErrorCode ?? "GALPACK_PROGRESS_CONFIRMATION_REQUIRED", result.Message ?? "导入携带进度，需要显式确认覆盖。");
            }

            var imported = result.Package!;
            var existingOwner = gameStore.GetPackageOwner(imported.PackageId);
            if (existingOwner is not null && existingOwner != userId)
                return GalGameHttp.Failure(c, 409, "GALPACK_PACKAGE_ID_CONFLICT", "同 ID 的剧情包已存在且属于其他用户。");

            // 社区包一律标记「未审核」；作者与来源署名原样保留。
            var stored = imported with { Unreviewed = true };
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
                userId,
                DateTimeOffset.UtcNow);
            gameStore.SavePackage(stored, manifest, userId);

            // 导入的包默认禁用钩子，需要用户显式确认后再启用。
            store.SetHooksEnabled(stored.PackageId, userId, false);

            var progressImported = false;
            if (result.Progress is not null && overwriteProgress)
            {
                store.Replace(stored.PackageId, userId, result.Progress with
                {
                    PackageId = stored.PackageId,
                    UserId = userId,
                    HooksEnabled = false,
                });
                progressImported = true;
            }

            return Results.Ok(ApiSuccess.Create(new GalPackImportResponse(
                stored.PackageId,
                true,
                stored.Unreviewed,
                false,
                progressImported,
                stored.Author,
                stored.SourceUrl), c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 预览（§12.7）
        // -------------------------------------------------------------------
        endpoints.MapGet("/api/v1/game-packages/{packageId}/preview", (
            string packageId,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            return Results.Ok(ApiSuccess.Create(new
            {
                preview = StoryPreviewEditor.Build(package),
                validation = validator.Validate(package),
            }, c.TraceIdentifier));
        });

        endpoints.MapPost("/api/v1/game-packages/{packageId}/preview", (
            string packageId,
            StoryPreviewEditRequest request,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var edits = (request?.Edits ?? Array.Empty<StoryTextEditRequest>())
                .Where(edit => edit is not null)
                .Select(edit => new StoryTextEdit(edit.SceneId, edit.DialogueIndex, edit.ChoiceId, edit.Text))
                .ToArray();

            var (edited, error) = StoryPreviewEditor.Apply(package, edits);
            if (edited is null)
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", error ?? "编辑内容无效。");

            var validation = validator.Validate(edited);
            if (!validation.Valid)
                return Results.Json(
                    new ApiFailure(null, new ApiError(
                        "GAME_PACKAGE_VALIDATION_FAILED",
                        "编辑后的游戏包未通过校验。",
                        new { validation.Errors }), c.TraceIdentifier),
                    statusCode: StatusCodes.Status422UnprocessableEntity);

            var checksum = GamePackageValidator.ComputeChecksum(edited);
            var manifest = gameStore.GetManifest(id);
            var updatedManifest = manifest is null
                ? new GamePackageManifest(
                    edited.PackageId, edited.SchemaVersion, edited.GeneratorVersion,
                    edited.ReviewPlanId, edited.SnapshotVersion, edited.EntrySceneId,
                    edited.Scenes.Length, checksum,
                    "/api/v1/game-packages/" + edited.PackageId + "/content",
                    userId, DateTimeOffset.UtcNow)
                : manifest with { Checksum = checksum };
            gameStore.SavePackage(edited, updatedManifest, userId);

            return Results.Ok(ApiSuccess.Create(new
            {
                preview = StoryPreviewEditor.Build(edited),
                validation,
            }, c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 多语言完成度（§12.9）
        // -------------------------------------------------------------------
        endpoints.MapGet("/api/v1/game-packages/{packageId}/i18n", (
            string packageId,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            return Results.Ok(ApiSuccess.Create(new
            {
                locales = StoryI18n.ComputeCoverage(package),
            }, c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 章节选择（§12.5）
        // -------------------------------------------------------------------
        endpoints.MapGet("/api/v1/game-packages/{packageId}/chapters", (
            string packageId,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var progress = store.Get(id, userId);
            return Results.Ok(ApiSuccess.Create(new
            {
                chapters = StoryChapters.Build(package, progress),
            }, c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 存档槽与播放设置（§12.2）
        // -------------------------------------------------------------------
        endpoints.MapGet("/api/v1/game-packages/{packageId}/playback", (
            string packageId,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var profile = store.GetProfile(id, userId);
            return Results.Ok(ApiSuccess.Create(new
            {
                slots = profile.Slots,
                settings = profile.Settings,
                slotCount = SaveSlotManager.SlotCount,
            }, c.TraceIdentifier));
        });

        endpoints.MapPut("/api/v1/game-packages/{packageId}/playback", (
            string packageId,
            StoryPlaybackProfileRequest request,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var current = store.GetProfile(id, userId);
            var slots = current.Slots.ToArray();
            foreach (var slot in request?.Slots ?? Array.Empty<StorySaveSlotRequest>())
            {
                if (slot is null || slot.Slot is < 1 or > SaveSlotManager.SlotCount)
                    continue;
                slots[slot.Slot - 1] = new SaveSlot(
                    slot.Slot,
                    slot.SceneId,
                    string.IsNullOrWhiteSpace(slot.SceneTitle) ? slot.SceneId : slot.SceneTitle!,
                    slot.FirstDialogueText ?? string.Empty,
                    slot.BranchSummary,
                    slot.Score,
                    DateTimeOffset.UtcNow);
            }

            var settings = (request?.Settings ?? current.Settings).Normalized();
            var profile = store.SaveProfile(id, userId, new StoryPlaybackProfile(slots, settings));
            return Results.Ok(ApiSuccess.Create(new
            {
                slots = profile.Slots,
                settings = profile.Settings,
                slotCount = SaveSlotManager.SlotCount,
            }, c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 钩子启用确认（§12.8）
        // -------------------------------------------------------------------
        endpoints.MapPost("/api/v1/game-packages/{packageId}/hooks", (
            string packageId,
            StoryHookActivationRequest request,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var enabled = request?.Enabled ?? false;
            store.SetHooksEnabled(id, userId, enabled);
            return Results.Ok(ApiSuccess.Create(new
            {
                packageId = id,
                hooksEnabled = enabled,
                declaredHooks = package.Hooks ?? Array.Empty<string>(),
            }, c.TraceIdentifier));
        });

        // -------------------------------------------------------------------
        // 重试合成此句（§12.10）
        // -------------------------------------------------------------------
        endpoints.MapPost("/api/v1/game-packages/{packageId}/voice/retry", async (
            string packageId,
            StoryVoiceRetryRequest request,
            HttpContext c,
            IGameStore gameStore) =>
        {
            var userId = GalGameHttp.GatewayUser(c, gatewayKey);
            if (userId is null)
                return GalGameHttp.Failure(c, 401, "AUTH_REQUIRED", "需要网关认证的用户身份。");
            if (!GalGameHttp.TryParseUuidV4(packageId, out var id))
                return GalGameHttp.Failure(c, 400, "VALIDATION_ERROR", "packageId 必须为 UUID v4。");

            var package = LoadOwnedPackage(gameStore, id, userId);
            if (package is null)
                return GalGameHttp.Failure(c, 404, "RESOURCE_NOT_FOUND", "游戏包不存在。");

            var voiceService = c.RequestServices.GetService<PackageVoiceService>();
            if (voiceService is null)
                return GalGameHttp.Failure(c, 503, "SERVICE_UNAVAILABLE", "语音合成服务不可用。");

            var result = await voiceService.SynthesizeLineAsync(
                package,
                request.SceneId,
                request.DialogueIndex,
                request.IncludeNarration,
                c.RequestAborted,
                request.Locale);

            if (!result.Succeeded || result.Audio is null || result.Reference is null)
                return GalGameHttp.Failure(c, 422, "VOICE_SYNTHESIS_FAILED",
                    "该句语音合成失败：" + (result.FailureType ?? "UNKNOWN"));

            gameStore.SaveAudio(result.Audio);

            // 首次合成失败时包内没有该音频引用，需要补上，否则音频端点取不到。
            var assets = package.Assets ?? Array.Empty<AssetRef>();
            if (!assets.Any(asset => asset is not null && asset.AssetId == result.Reference.AssetId))
            {
                var enriched = package with { Assets = assets.Concat(new[] { result.Reference }).ToArray() };
                var checksum = GamePackageValidator.ComputeChecksum(enriched);
                var manifest = gameStore.GetManifest(id);
                var updatedManifest = manifest is null
                    ? new GamePackageManifest(
                        enriched.PackageId, enriched.SchemaVersion, enriched.GeneratorVersion,
                        enriched.ReviewPlanId, enriched.SnapshotVersion, enriched.EntrySceneId,
                        enriched.Scenes.Length, checksum,
                        "/api/v1/game-packages/" + enriched.PackageId + "/content",
                        userId, DateTimeOffset.UtcNow)
                    : manifest with { Checksum = checksum };
                gameStore.SavePackage(enriched, updatedManifest, userId);
            }

            return Results.Ok(ApiSuccess.Create(new
            {
                assetId = result.Reference.AssetId,
                uri = result.Reference.Uri,
            }, c.TraceIdentifier));
        });
    }

    // ========================================================================
    // 辅助
    // ========================================================================

    /// <summary>读取当前用户拥有的剧情包；不存在或不属于当前用户时返回 null。</summary>
    private static GamePackage? LoadOwnedPackage(IGameStore gameStore, Guid packageId, string userId)
    {
        var owner = gameStore.GetPackageOwner(packageId);
        var package = gameStore.GetPackage(packageId);
        if (owner is null || package is null || owner != userId)
            return null;
        return package;
    }

    /// <summary>解析表单里的布尔标记（true / 1）。</summary>
    private static bool ParseBool(string? value)
        => !string.IsNullOrWhiteSpace(value)
           && (value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || value.Trim() == "1");
}
