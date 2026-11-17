<#
.SYNOPSIS
    Останавливает и удаляет авто-коммит для "Techpark distant".

.EXAMPLE
    .\Tools\uninstall-git-autocommit.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoPath,
    [string]$TaskName = 'TechparkDistant-GitAutoCommit',
    [switch]$KeepRepo
)

$ErrorActionPreference = 'Continue'
if (-not $RepoPath) {
    $RepoPath = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}
$RepoPath = (Resolve-Path $RepoPath).Path

# 1. Остановить задачу
try { Stop-ScheduledTask -TaskName $TaskName -ErrorAction Stop; Write-Host "Задача '$TaskName' остановлена." } catch { }
try { Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction Stop; Write-Host "Задача '$TaskName' удалена." } catch { }

# 2. Удалить файл автозагрузки (если использовался)
$startup = [Environment]::GetFolderPath('Startup')
$cmdPath = Join-Path $startup 'TechparkDistant-GitAutoCommit.cmd'
if (Test-Path $cmdPath) { Remove-Item $cmdPath -Force; Write-Host "Удалён $cmdPath" }

# 3. Убить процесс по PID-файлу
$pidFile = Join-Path $RepoPath '.git\dsh-autocommit.pid'
if (Test-Path $pidFile) {
    $procId = [int]((Get-Content $pidFile -Raw).Trim())
    try {
        Stop-Process -Id $procId -Force -ErrorAction Stop
        Write-Host "Процесс авто-коммита (PID $procId) остановлен."
    } catch {
        Write-Host "Процесс PID $procId уже не работает."
    }
    Remove-Item $pidFile -Force -ErrorAction SilentlyContinue
}

if (-not $KeepRepo) {
    Write-Host ''
    Write-Host 'Репозиторий .git НЕ удалён — вся история сохранена.' -ForegroundColor Green
    Write-Host "Удалить историю полностью: Remove-Item -Recurse -Force `"$RepoPath\.git`""
}
