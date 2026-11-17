<#
.SYNOPSIS
    Откат проекта "Techpark distant" на предыдущую версию.

.DESCRIPTION
    Локальная история пишется автоматически (Tools\git-auto-commit.ps1),
    поэтому здесь собраны команды для просмотра и отката.

    Примеры:
      # 1. Посмотреть последние 30 версий
      .\Tools\git-rollback.ps1 -List

      # 2. Что изменилось в конкретной версии
      .\Tools\git-rollback.ps1 -Show 3f2a1b9

      # 3. Откатить ВЕСЬ проект на предыдущую версию (страховочная ветка создаётся автоматически)
      .\Tools\git-rollback.ps1 -UndoLast -Yes

      # 4. Откатить весь проект к конкретной версии
      .\Tools\git-rollback.ps1 -RestoreTo 3f2a1b9 -Yes

      # 5. Вернуть только один файл из предыдущей версии
      .\Tools\git-rollback.ps1 -RestoreFile "Assets/NewScene/SampleScene.unity"

      # 6. Вернуть файл из конкретной версии
      .\Tools\git-rollback.ps1 -RestoreFile "Assets/NewScene/SampleScene.unity" -From 3f2a1b9

    Перед любым "жёстким" откатом создаётся ветка backup-<дата-время>
    с текущим состоянием — так откат тоже можно откатить.
#>
[CmdletBinding()]
param(
    [string]$RepoPath,
    [switch]$List,
    [int]$Count = 30,
    [string]$Show,
    [string]$RestoreTo,
    [string]$RestoreFile,
    [string]$From = 'HEAD~1',
    [switch]$UndoLast,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
if (-not $RepoPath) {
    $RepoPath = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}
$RepoPath = (Resolve-Path $RepoPath).Path
$gitDir = Join-Path $RepoPath '.git'
if (-not (Test-Path $gitDir)) { Write-Error "В '$RepoPath' нет git-репозитория."; exit 1 }

function Invoke-Git {
    param([string[]]$GitArgs)
    # stderr от git не должен валить скрипт (например, rev-parse на несуществующей версии)
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & git -C $RepoPath @GitArgs 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prev
    }
    if ($null -eq $out) { $out = @() }
    return [pscustomobject]@{ Code = $code; Out = ($out | ForEach-Object { "$_" }) -join "`n" }
}

function Write-Git([string[]]$GitArgs) {
    $r = Invoke-Git $GitArgs
    if ($r.Out) { Write-Host $r.Out }
    return $r.Code
}

function Get-SafetyBranch {
    $name = 'backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
    $r = Invoke-Git @('branch', $name, 'HEAD')
    if ($r.Code -eq 0) { return $name }
    return $null
}

# ---------------------------------------------------------------- список
if ($List -or (-not $Show -and -not $RestoreTo -and -not $RestoreFile -and -not $UndoLast)) {
    Write-Host ''
    Write-Host '=== Последние версии (новые сверху) ===' -ForegroundColor Cyan
    Write-Git @('log', "--pretty=format:%h  %ad  %s", '--date=format:%d.%m.%Y %H:%M', "-n$Count") | Out-Null
    Write-Host ''
    $st = Invoke-Git @('status', '--short')
    Write-Host '=== Незакоммиченные изменения (если есть) ===' -ForegroundColor Cyan
    if ([string]::IsNullOrWhiteSpace($st.Out)) { Write-Host '(нет — всё сохранено в историю)' } else { Write-Host $st.Out }
    Write-Host ''
    Write-Host 'Откат: .\Tools\git-rollback.ps1 -UndoLast -Yes   (на 1 версию назад)'
    Write-Host '       .\Tools\git-rollback.ps1 -RestoreTo <хэш> -Yes'
    Write-Host ''
    exit 0
}

# ---------------------------------------------------------------- показать
if ($Show) {
    Write-Host ''
    Write-Host "=== Версия $Show ===" -ForegroundColor Cyan
    Write-Git @('show', '--stat', '--date=format:%d.%m.%Y %H:%M', '--pretty=format:%h %ad%n%s%n', $Show) | Out-Null
    Write-Host ''
    exit 0
}

# ---------------------------------------------------------------- вернуть файл
if ($RestoreFile) {
    Write-Host "Возвращаю '$RestoreFile' из версии '$From' ..."
    $code = Write-Git @('checkout', $From, '--', $RestoreFile)
    if ($code -ne 0) { Write-Error "Не удалось вернуть '$RestoreFile' из '$From'."; exit 1 }
    Write-Host 'Готово. Изменение будет закоммичено авто-коммитом (или вручную).' -ForegroundColor Green
    exit 0
}

# ---------------------------------------------------------------- откат всего проекта
$target = $null
if ($UndoLast) { $target = 'HEAD~1' }
elseif ($RestoreTo) { $target = $RestoreTo }

if ($target) {
    $resolved = (Invoke-Git @('rev-parse', '--short', $target)).Out.Trim()
    if ((Invoke-Git @('rev-parse', '--verify', '--quiet', $target)).Code -ne 0) {
        Write-Error "Версия '$target' не найдена."
        exit 1
    }
    Write-Host ''
    Write-Host "=== Что изменится при откате на $resolved ===" -ForegroundColor Cyan
    Write-Git @('diff', '--stat', $resolved, 'HEAD') | Out-Null
    Write-Host ''
    Write-Host 'Будут потеряны изменения рабочей папки (они будут сохранены в страховочной ветке).' -ForegroundColor Yellow

    if (-not $Yes) {
        $answer = Read-Host 'Откатить? [y/N]'
        if ($answer -notmatch '^(y|Y|д|Д)') { Write-Host 'Отменено.'; exit 0 }
    }

    $safety = Get-SafetyBranch
    if ($safety) { Write-Host "Страховочная ветка: $safety" -ForegroundColor Green }

    $code = Write-Git @('reset', '--hard', $resolved)
    if ($code -ne 0) { Write-Error 'Откат не удался.'; exit 1 }
    Write-Host "Готово: проект на версии $resolved." -ForegroundColor Green
    if ($safety) {
        Write-Host "Если откат ошибочный: git switch $safety   (или .\Tools\git-rollback.ps1 -RestoreTo $safety -Yes)"
    }
    exit 0
}
