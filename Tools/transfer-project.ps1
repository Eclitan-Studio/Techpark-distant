<#
.SYNOPSIS
    Передача проекта "Techpark distant" с компьютера на компьютер.

.DESCRIPTION
    Четыре сценария (подробности — Tools\TRANSFER.md):

      bundle      один файл со всей историей — отправить любым способом
      zip         архив исходников без .git — если на другом ПК git не нужен
      init-bare   один раз: создать "передаточный" bare-репозиторий (флешка,
                  внешний диск, сетевая папка, папка в облаке) и запушить
      push        отправить текущие версии в этот bare-репозиторий
      pull        забрать версии с другого компьютера
      join        один раз: подключить уже существующую папку проекта к
                  bare-репозиторию (git init + fetch + reset)
      status      сравнить локальное состояние с передаточным репозиторием

.EXAMPLE
    # один раз: вынести репозиторий на флешку E:
    .\Tools\transfer-project.ps1 -Action init-bare -Path "E:\Techpark-git.git"

.EXAMPLE
    # перед уходом с работы
    .\Tools\transfer-project.ps1 -Action push -Path "E:\Techpark-git.git"

.EXAMPLE
    # на домашнем ПК, в уже существующей папке проекта
    .\Tools\transfer-project.ps1 -Action pull -Path "E:\Techpark-git.git"

.EXAMPLE
    # разовая передача одним файлом
    .\Tools\transfer-project.ps1 -Action bundle
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('bundle', 'zip', 'init-bare', 'push', 'pull', 'join', 'status')]
    [string]$Action,

    [string]$Path,
    [string]$OutDir,
    [string]$RepoPath,
    [string]$RemoteName = 'transfer',
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'

if (-not $RepoPath) {
    $RepoPath = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
}
$RepoPath = (Resolve-Path $RepoPath).Path
$gitDir = Join-Path $RepoPath '.git'
if (-not (Test-Path $gitDir)) { Write-Error "В '$RepoPath' нет git-репозитория."; exit 1 }

if (-not $OutDir) { $OutDir = Join-Path (Split-Path $RepoPath -Parent) 'TechparkTransfers' }

function Invoke-Git {
    param([string[]]$GitArgs, [switch]$AllowFail)
    # git пишет часть служебных сообщений в stderr; при ErrorActionPreference=Stop
    # PowerShell 5.1 превращает их в исключение — поэтому локально глушим.
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $out = & git -C $RepoPath @GitArgs 2>&1
        $code = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $prev
    }
    if ($null -eq $out) { $out = @() }
    $text = ($out | ForEach-Object { "$_" }) -join "`n"
    if ($code -ne 0 -and -not $AllowFail) {
        Write-Host $text -ForegroundColor Red
        throw "git $($GitArgs -join ' ') — код $code"
    }
    return [pscustomobject]@{ Code = $code; Out = $text }
}

function Test-Remote {
    $r = Invoke-Git @('remote', 'get-url', $RemoteName) -AllowFail
    return ($r.Code -eq 0)
}

function Add-Remote([string]$url) {
    if (Test-Remote) {
        Invoke-Git @('remote', 'set-url', $RemoteName, $url) | Out-Null
        Write-Host "remote '$RemoteName' → $url (обновлён)"
    } else {
        Invoke-Git @('remote', 'add', $RemoteName, $url) | Out-Null
        Write-Host "remote '$RemoteName' → $url (добавлен)"
    }
}

function Get-Timestamp { Get-Date -Format 'yyyyMMdd-HHmm' }

function Format-Size([long]$bytes) {
    if ($bytes -gt 1GB) { return '{0:N2} ГБ' -f ($bytes / 1GB) }
    if ($bytes -gt 1MB) { return '{0:N1} МБ' -f ($bytes / 1MB) }
    return '{0:N0} КБ' -f ($bytes / 1KB)
}

Write-Host ''
Write-Host "Проект: $RepoPath" -ForegroundColor Cyan
Write-Host "Действие: $Action" -ForegroundColor Cyan
Write-Host ''

switch ($Action) {

    'bundle' {
        New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
        $file = Join-Path $OutDir ("Techpark-distant-{0}.bundle" -f (Get-Timestamp))
        Invoke-Git @('bundle', 'create', $file, '--all') | Out-Null
        $size = (Get-Item $file).Length
        Write-Host "Готово: $file ($(Format-Size $size))" -ForegroundColor Green
        Write-Host ''
        Write-Host 'Передать файл любым способом, затем на другом компьютере:' -ForegroundColor Yellow
        Write-Host "  git clone `"$file`" `"Techpark distant`""
        Write-Host '  # или подключить в уже существующую папку проекта:'
        Write-Host "  git init -b main; git remote add bundle `"$file`"; git fetch bundle --tags; git reset --hard bundle/main"
    }

    'zip' {
        New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
        $file = Join-Path $OutDir ("Techpark-distant-{0}.zip" -f (Get-Timestamp))
        # В архив попадают только файлы из истории (Assets, Packages, ProjectSettings, ...),
        # без Library/Temp/obj и без .git
        Invoke-Git @('archive', '--format=zip', '-o', $file, 'HEAD') | Out-Null
        $size = (Get-Item $file).Length
        Write-Host "Готово: $file ($(Format-Size $size))" -ForegroundColor Green
        Write-Host 'Распаковать на другом ПК и открыть папку через Unity Hub.' -ForegroundColor Yellow
        Write-Host 'Library Unity пересоберёт сама (первый запуск займёт пару минут).'
    }

    'init-bare' {
        if (-not $Path) { Write-Error '-Path обязателен: куда положить bare-репозиторий (например E:\Techpark-git.git)'; exit 1 }
        if (Test-Path $Path) {
            if (-not (Test-Path (Join-Path $Path 'HEAD'))) {
                Write-Error "'$Path' уже существует и не похож на bare-репозиторий."
                exit 1
            }
            Write-Host "Bare-репозиторий уже есть: $Path" -ForegroundColor Yellow
        } else {
            Invoke-Git @('init', '--bare', '-b', 'main', $Path) | Out-Null
            Write-Host "Создан bare-репозиторий: $Path" -ForegroundColor Green
        }
        # HEAD должен указывать на main, иначе clone с хранилища не выберет ветку
        $prev = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        try { & git -C $Path symbolic-ref HEAD refs/heads/main | Out-Null } finally { $ErrorActionPreference = $prev }
        Add-Remote $Path
        Invoke-Git @('push', $RemoteName, '--all') | Out-Null
        Invoke-Git @('push', $RemoteName, '--tags') | Out-Null
        Write-Host 'Вся история отправлена.' -ForegroundColor Green
    }

    'push' {
        if (-not $Path) { Write-Error '-Path обязателен (путь к bare-репозиторию)'; exit 1 }
        Add-Remote $Path
        Invoke-Git @('push', $RemoteName, '--all') | Out-Null
        Invoke-Git @('push', $RemoteName, '--tags') | Out-Null
        Write-Host 'История отправлена.' -ForegroundColor Green
    }

    'pull' {
        if (-not $Path) { Write-Error '-Path обязателен (путь к bare-репозиторию)'; exit 1 }
        Add-Remote $Path
        Invoke-Git @('fetch', $RemoteName, '--tags') | Out-Null
        $branch = (Invoke-Git @('rev-parse', '--abbrev-ref', 'HEAD')).Out.Trim()
        $counts = Invoke-Git @('rev-list', '--left-right', '--count', "$RemoteName/$branch...HEAD")
        $parts = $counts.Out.Trim() -split '\s+'
        $behind = [int]$parts[0]
        $ahead  = [int]$parts[1]
        Write-Host "На другом ПК новее на $behind версий, локально не отправлено: $ahead"
        if ($behind -eq 0) { Write-Host 'Обновлений нет — всё актуально.' -ForegroundColor Green; break }
        if ($ahead -gt 0) {
            Write-Host 'Есть локальные коммиты, которых нет на другом ПК — нужен обычный git merge/rebase.' -ForegroundColor Yellow
            Write-Host 'Проверьте вручную: git log --oneline --left-right --graph transfer/main...HEAD'
            break
        }
        Invoke-Git @('merge', '--ff-only', "$RemoteName/$branch") | Out-Null
        Write-Host "Проект обновлён до $RemoteName/$branch." -ForegroundColor Green
    }

    'join' {
        if (-not $Path) { Write-Error '-Path обязателен (путь к bare-репозиторию)'; exit 1 }
        if (Test-Path (Join-Path $RepoPath '.git')) {
            Write-Error "В '$RepoPath' уже есть .git — join не нужен. Используйте -Action pull."
            exit 1
        }
        Write-Host 'Внимание: файлы проекта будут приведены к версии из передаточного репозитория.' -ForegroundColor Yellow
        if (-not $Yes) {
            $answer = Read-Host 'Продолжить? [y/N]'
            if ($answer -notmatch '^(y|Y|д|Д)') { Write-Host 'Отменено.'; exit 0 }
        }
        if (-not (Test-Path $Path)) { Write-Error "Не найден передаточный репозиторий '$Path'."; exit 1 }
        Invoke-Git @('init', '-b', 'main') | Out-Null
        Invoke-Git @('remote', 'add', $RemoteName, $Path) | Out-Null
        Invoke-Git @('fetch', $RemoteName, '--tags') | Out-Null
        $ref = Invoke-Git @('rev-parse', '--verify', '--quiet', "$RemoteName/main") -AllowFail
        if ($ref.Code -ne 0) {
            Write-Error "В '$Path' нет ветки main."
            exit 1
        }
        Invoke-Git @('reset', '--hard', "$RemoteName/main") | Out-Null
        Write-Host 'Папка подключена к истории.' -ForegroundColor Green
        Write-Host 'Рекомендуется запустить: .\Tools\install-git-autocommit.ps1' -ForegroundColor Yellow
    }

    'status' {
        if (-not $Path) { Write-Error '-Path обязателен (путь к bare-репозиторию)'; exit 1 }
        if (-not (Test-Remote)) { Write-Error "remote '$RemoteName' не настроен. Сначала -Action pull или -Action push."; exit 1 }
        Invoke-Git @('fetch', $RemoteName, '--tags', '--prune') | Out-Null
        Write-Host '=== Локально не отправлено ===' -ForegroundColor Cyan
        $ahead = Invoke-Git @('log', '--oneline', "$RemoteName/main..HEAD", '-n', '20') -AllowFail
        if ([string]::IsNullOrWhiteSpace($ahead.Out)) { Write-Host '(нет)' } else { Write-Host $ahead.Out }
        Write-Host ''
        Write-Host '=== В transfer новее, чем локально ===' -ForegroundColor Cyan
        $behind = Invoke-Git @('log', '--oneline', "HEAD..$RemoteName/main", '-n', '20') -AllowFail
        if ([string]::IsNullOrWhiteSpace($behind.Out)) { Write-Host '(нет)' } else { Write-Host $behind.Out }
    }
}

Write-Host ''
