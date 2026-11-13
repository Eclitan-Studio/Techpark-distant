<#
.SYNOPSIS
    Устанавливает автозапуск авто-коммита (Windows Task Scheduler) и запускает его.

.DESCRIPTION
    Создаёт задачу "TechparkDistant-GitAutoCommit", которая стартует при входе
    пользователя и держит в фоне Tools\git-auto-commit.ps1.

    Если зарегистрировать задачу не удалось (нет прав), создаётся ярлык в
    автозагрузке пользователя — эффект тот же, окно не показывается.

.EXAMPLE
    .\Tools\install-git-autocommit.ps1
#>
[CmdletBinding()]
param(
    [string]$RepoPath,
    [string]$TaskName = 'TechparkDistant-GitAutoCommit',
    [switch]$SkipStart
)

$ErrorActionPreference = 'Stop'
if (-not $RepoPath) {
    $RepoPath = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}
$RepoPath = (Resolve-Path $RepoPath).Path
$scriptPath = Join-Path $RepoPath 'Tools\git-auto-commit.ps1'
$psExe = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'

if (-not (Test-Path $scriptPath)) { Write-Error "Не найден $scriptPath"; exit 1 }
if (-not (Test-Path $psExe)) { Write-Error "Не найден $psExe"; exit 1 }

$arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$scriptPath`" -RepoPath `"$RepoPath`""

Write-Host "Репозиторий : $RepoPath"
Write-Host "PowerShell  : $psExe"
Write-Host ''

$registered = $false
try {
    $action = New-ScheduledTaskAction -Execute $psExe -Argument $arguments -WorkingDirectory $RepoPath
    $trigger = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"
    $trigger.Delay = 'PT15S'
    $settings = New-ScheduledTaskSettingsSet `
        -AllowStartIfOnBatteries `
        -DontStopIfGoingOnBatteries `
        -StartWhenAvailable `
        -RestartCount 5 `
        -RestartInterval (New-TimeSpan -Minutes 1) `
        -ExecutionTimeLimit ([TimeSpan]::Zero) `
        -MultipleInstances IgnoreNew
    $principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited

    Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger `
        -Settings $settings -Principal $principal -Force `
        -Description 'Techpark distant: авто-коммит локальной истории Git после каждого изменения' | Out-Null
    $registered = $true
    Write-Host "Задача планировщика '$TaskName' зарегистрирована." -ForegroundColor Green
} catch {
    Write-Host "Планировщик недоступен ($($_.Exception.Message)). Использую автозагрузку." -ForegroundColor Yellow
}

if (-not $registered) {
    $startup = [Environment]::GetFolderPath('Startup')
    $cmdPath = Join-Path $startup 'TechparkDistant-GitAutoCommit.cmd'
    $cmd = '@echo off' + "`r`n" +
           "start `"`" /min `"$psExe`" $arguments" + "`r`n"
    [System.IO.File]::WriteAllText($cmdPath, $cmd, [System.Text.Encoding]::Default)
    Write-Host "Создан файл автозагрузки: $cmdPath" -ForegroundColor Green
}

if (-not $SkipStart) {
    try {
        Start-ScheduledTask -TaskName $TaskName -ErrorAction Stop
        Write-Host 'Задача запущена.' -ForegroundColor Green
    } catch {
        Write-Host "Не удалось запустить задачу ($($_.Exception.Message)). Запускаю вручную..." -ForegroundColor Yellow
        Start-Process -FilePath $psExe -ArgumentList $arguments -WindowStyle Hidden | Out-Null
        Write-Host 'Процесс авто-коммита запущен.' -ForegroundColor Green
    }
    Start-Sleep -Seconds 2
    $pidFile = Join-Path $RepoPath '.git\dsh-autocommit.pid'
    if (Test-Path $pidFile) {
        $procId = (Get-Content $pidFile -Raw).Trim()
        Write-Host "Авто-коммит работает (PID $procId). Лог: .git\dsh-autocommit.log" -ForegroundColor Green
    } else {
        Write-Host 'PID-файл ещё не создан — проверьте через пару секунд: .git\dsh-autocommit.log' -ForegroundColor Yellow
    }
}
