<#
.SYNOPSIS
    Авто-коммит локальной истории Git для проекта "Techpark distant".

.DESCRIPTION
    Работает как фоновый сторож: каждые N секунд проверяет `git status`.
    Как только в проекте что-то изменилось (сохранён скрипт, сцена, префаб,
    добавлен файл и т.п.) и изменения "устоялись" (DebounceSeconds без новых
    правок) — делает коммит в локальный репозиторий.

    Благодаря этому в любой момент можно откатиться на предыдущую версию
    через Tools\git-rollback.ps1.

    Что НЕ попадает в историю: Library, Temp, obj, Logs, UserSettings,
    .vs, .idea, сборки *.apk, graphify-out (см. .gitignore).

.PARAMETER RepoPath
    Корень git-репозитория. По умолчанию — папка на уровень выше Tools.

.PARAMETER IntervalSeconds
    Как часто проверять изменения (по умолчанию 5 сек).

.PARAMETER DebounceSeconds
    Сколько секунд тишины ждать после последней правки перед коммитом
    (по умолчанию 60 сек). Так серия правок одного файла или импорт
    ассетов Unity превращаются в один коммит, а не в десяток.

.PARAMETER MaxWaitSeconds
    Даже если правки идут непрерывно, коммит будет делаться не реже,
    чем раз в столько секунд (по умолчанию 300).

.PARAMETER Once
    Сделать одну проверку и коммит (если есть изменения) и выйти.
    Удобно для ручного запуска.

.EXAMPLE
    .\Tools\git-auto-commit.ps1 -Once
#>
[CmdletBinding()]
param(
    [string]$RepoPath,
    [int]$IntervalSeconds = 5,
    [int]$DebounceSeconds = 60,
    [int]$MaxWaitSeconds = 300,
    [switch]$Once
)

$ErrorActionPreference = 'Stop'

if (-not $RepoPath) {
    $RepoPath = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}
$RepoPath = (Resolve-Path $RepoPath).Path
$gitDir = Join-Path $RepoPath '.git'
$logFile = Join-Path $gitDir 'dsh-autocommit.log'
$pidFile = Join-Path $gitDir 'dsh-autocommit.pid'
$msgFile = Join-Path $gitDir 'dsh-autocommit-msg.txt'
$maxLogBytes = 2MB

if (-not (Test-Path $gitDir)) {
    Write-Error "В папке '$RepoPath' нет git-репозитория (.git). Сначала выполните: git init"
    exit 1
}

function Write-Log {
    param([string]$Message, [string]$Level = 'INFO')
    $line = '{0} [{1}] {2}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Level, $Message
    try {
        if ((Test-Path $logFile) -and ((Get-Item $logFile).Length -gt $maxLogBytes)) {
            Move-Item -LiteralPath $logFile -Destination ($logFile + '.1') -Force
        }
        [System.IO.File]::AppendAllText($logFile, $line + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
    } catch { }
    Write-Host $line
}

function Invoke-Git {
    param([string[]]$GitArgs)
    # Служебные сообщения git уходят в stderr; при ErrorActionPreference=Stop
    # PowerShell 5.1 считает их ошибкой — локально глушим.
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & git -C $RepoPath @GitArgs 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prev
    }
    if ($null -eq $out) { $out = @() }
    return [pscustomobject]@{
        Code = $code
        Out  = ($out | ForEach-Object { "$_" }) -join "`n"
    }
}

function Get-StatusSnapshot {
    $r = Invoke-Git @('status', '--porcelain')
    if ($r.Code -ne 0) { return $null }
    return $r.Out
}

function Test-GitBusy {
    foreach ($f in @('index.lock', 'MERGE_HEAD', 'CHERRY_PICK_HEAD', 'rebase-merge', 'rebase-apply')) {
        if (Test-Path (Join-Path $gitDir $f)) { return $true }
    }
    return $false
}

function New-Commit {
    if (Test-GitBusy) {
        Write-Log 'Git занят (index.lock / merge / rebase) — откладываю коммит' 'WARN'
        return $false
    }

    $add = Invoke-Git @('add', '-A', '--', '.')
    if ($add.Code -ne 0) {
        Write-Log "git add завершился с ошибкой: $($add.Out)" 'ERROR'
        return $false
    }

    $diff = Invoke-Git @('diff', '--cached', '--name-status')
    if ($diff.Code -ne 0) {
        Write-Log "git diff завершился с ошибкой: $($diff.Out)" 'ERROR'
        return $false
    }
    $changes = @($diff.Out -split "`n" | Where-Object { $_.Trim() -ne '' })
    if ($changes.Count -eq 0) { return $false }

    $stamp = Get-Date -Format 'yyyy-MM-dd HH:mm:ss'
    $shown = $changes | Select-Object -First 25
    $body = ($shown -join "`n")
    if ($changes.Count -gt $shown.Count) {
        $body += "`n... и ещё $($changes.Count - $shown.Count) файл(ов)"
    }
    $message = "auto: $stamp — изменено файлов: $($changes.Count)`n`n$body`n"
    [System.IO.File]::WriteAllText($msgFile, $message, (New-Object System.Text.UTF8Encoding($false)))

    $commit = Invoke-Git @('commit', '-q', '-F', $msgFile)
    if ($commit.Code -ne 0) {
        Write-Log "git commit завершился с ошибкой: $($commit.Out)" 'ERROR'
        return $false
    }
    $hash = (Invoke-Git @('rev-parse', '--short', 'HEAD')).Out.Trim()
    Write-Log "Коммит $hash создан (файлов: $($changes.Count))"
    return $true
}

# ---------------------------------------------------------------- Once mode
if ($Once) {
    $snapshot = Get-StatusSnapshot
    if ([string]::IsNullOrWhiteSpace($snapshot)) {
        Write-Host 'Изменений нет — коммит не нужен.'
        exit 0
    }
    if (New-Commit) { exit 0 } else { exit 1 }
}

# ------------------------------------------------------ Single instance guard
$mutex = New-Object System.Threading.Mutex($false, 'Local\TechparkDistant-GitAutoCommit')
try {
    if (-not $mutex.WaitOne(0)) {
        Write-Host 'Авто-коммит уже запущен в другом процессе — выхожу.'
        exit 0
    }
} catch {
    Write-Host "Не удалось создать mutex: $_"
}

try {
    [System.IO.File]::WriteAllText($pidFile, "$PID", (New-Object System.Text.UTF8Encoding($false)))
    Write-Log "Старт авто-коммита. Репозиторий: $RepoPath, интервал ${IntervalSeconds}с, debounce ${DebounceSeconds}с"

    $lastSnapshot = Get-StatusSnapshot
    if ($null -eq $lastSnapshot) { $lastSnapshot = '' }
    # $dirtySince — момент последнего замеченного изменения (для debounce)
    $dirtySince = if ([string]::IsNullOrWhiteSpace($lastSnapshot)) { $null } else { Get-Date }
    $lastCommitAt = Get-Date

    while ($true) {
        Start-Sleep -Seconds $IntervalSeconds

        $snapshot = Get-StatusSnapshot
        if ($null -eq $snapshot) {
            Write-Log 'git status недоступен — повтор через интервал' 'WARN'
            continue
        }

        if ([string]::IsNullOrWhiteSpace($snapshot)) {
            $dirtySince = $null
            $lastSnapshot = ''
            $lastCommitAt = Get-Date
            continue
        }

        if ($snapshot -ne $lastSnapshot) {
            $lastSnapshot = $snapshot
            $dirtySince = Get-Date
        }
        if ($null -eq $dirtySince) { $dirtySince = Get-Date }

        $quietFor   = ((Get-Date) - $dirtySince).TotalSeconds
        $waitingFor = ((Get-Date) - $lastCommitAt).TotalSeconds

        if ($quietFor -ge $DebounceSeconds -or $waitingFor -ge $MaxWaitSeconds) {
            if (New-Commit) {
                $lastCommitAt = Get-Date
                $dirtySince = $null
                $lastSnapshot = Get-StatusSnapshot
                if ($null -eq $lastSnapshot) { $lastSnapshot = '' }
            } else {
                # не удалось закоммитить — попробуем на следующем круге
                $dirtySince = Get-Date
            }
        }
    }
}
finally {
    try { $mutex.ReleaseMutex() } catch { }
    try { Remove-Item -LiteralPath $pidFile -Force -ErrorAction SilentlyContinue } catch { }
}
