# 迭代交付自检脚本（方案 §16 验收 + 交付质量要求）
#
# 用途：在本地一次性核验本轮迭代涉及的服务是否「编译无错无警、测试全绿」。
# 用法：
#   pwsh ./scripts/verify-iteration.ps1
#   pwsh ./scripts/verify-iteration.ps1 -SkipFrontend
#
# 说明：脚本只做构建与测试，不启动任何外部依赖（Mongo/Neo4j/MySQL 均为集成测试范畴，
# 与 CI 的分片策略一致：CI 也只跑单元/契约测试）。

param(
    [switch]$SkipFrontend,
    [switch]$SkipBackend
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$results = New-Object System.Collections.Generic.List[object]

function Invoke-Check {
    param(
        [string]$Name,
        [scriptblock]$Command,
        [string]$WorkingDirectory = $root
    )
    Write-Host ""
    Write-Host "=== $Name ===" -ForegroundColor Cyan
    Push-Location $WorkingDirectory
    try {
        & $Command
        $code = if ($LASTEXITCODE -ne $null) { $LASTEXITCODE } else { 0 }
    }
    catch {
        Write-Host $_.Exception.Message -ForegroundColor Red
        $code = 1
    }
    finally {
        Pop-Location
    }
    $script:results.Add([pscustomobject]@{ Check = $Name; ExitCode = $code })
    if ($code -ne 0) {
        Write-Host "FAILED: $Name (exit $code)" -ForegroundColor Red
    }
}

if (-not $SkipBackend) {
    Invoke-Check -Name "build KnowledgeService" -Command { dotnet build backend/KnowledgeService/KnowledgeService.slnx --nologo }
    Invoke-Check -Name "test  KnowledgeService" -Command { dotnet test backend/KnowledgeService/KnowledgeService.Tests/KnowledgeService.Tests.csproj --nologo }
    Invoke-Check -Name "build PracticeService" -Command { dotnet build backend/PracticeService/PracticeService.slnx --nologo }
    Invoke-Check -Name "test  PracticeService" -Command { dotnet test backend/PracticeService/PracticeService.Tests/PracticeService.Tests.csproj --nologo }
    Invoke-Check -Name "build GalGameService" -Command { dotnet build backend/GalGameService/GalGame.GalGameService.csproj --nologo }
    Invoke-Check -Name "test  GalGameService" -Command { dotnet test backend/GalGameService/Tests/GalGame.GalGameService.Tests.csproj --nologo }
    Invoke-Check -Name "build gateway" -Command { npm run build } -WorkingDirectory (Join-Path $root 'gateway')
    Invoke-Check -Name "test  gateway" -Command { npm test } -WorkingDirectory (Join-Path $root 'gateway')
}

if (-not $SkipFrontend) {
    Invoke-Check -Name "frontend typecheck" -Command { npm run typecheck } -WorkingDirectory (Join-Path $root 'frontend')
    Invoke-Check -Name "frontend unit tests" -Command { npm test } -WorkingDirectory (Join-Path $root 'frontend')
    Invoke-Check -Name "frontend build" -Command { npm run build } -WorkingDirectory (Join-Path $root 'frontend')
}

Write-Host ""
Write-Host "=== 汇总 ===" -ForegroundColor Cyan
$results | ForEach-Object {
    $mark = if ($_.ExitCode -eq 0) { 'PASS' } else { 'FAIL' }
    "{0,-6} {1}" -f $mark, $_.Check
}
$failed = @($results | Where-Object { $_.ExitCode -ne 0 })
Write-Host ""
Write-Host ("总计 {0} 项，失败 {1} 项" -f $results.Count, $failed.Count)
if ($failed.Count -gt 0) {
    exit 1
}

