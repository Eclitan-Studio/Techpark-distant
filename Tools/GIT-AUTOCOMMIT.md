# Локальная история версий (Git) — Techpark distant

В проекте включён **локальный Git** с **автоматическими коммитами**: любое
изменение файлов проекта (скрипт, сцена, префаб, материал, настройка) через
несколько секунд само попадает в историю. В любой момент можно откатиться на
любую предыдущую версию.

Ничего никуда не отправляется — репозиторий целиком лежит в
`D:\Techpark distant\.git`, сеть и GitHub не используются.

---

## 1. Что уже настроено

| Что | Где |
|---|---|
| Репозиторий | `D:\Techpark distant\.git` (ветка `main`) |
| Базовая версия (точка отсчёта) | коммит `351b6f7`, тег `baseline-2026-11-13` |
| Авто-коммит | `Tools\git-auto-commit.ps1` (фоновый процесс) |
| Автозапуск | задача планировщика `TechparkDistant-GitAutoCommit` (стартует при входе в Windows) |
| Лог авто-коммита | `.git\dsh-autocommit.log` |
| Откат | `Tools\git-rollback.ps1` |
| Установка / удаление автозапуска | `Tools\install-git-autocommit.ps1` / `Tools\uninstall-git-autocommit.ps1` |

В историю **не попадает** (пересоздаётся Unity, весит гигабайты) — см. `.gitignore`:
`Library/`, `Temp/`, `obj/`, `Logs/`, `UserSettings/`, `.vs/`, `.idea/`,
`*.apk`, `*.sln`, `*.csproj`, `graphify-out/`.
История хранит только исходники: `Assets/`, `Packages/`, `ProjectSettings/`,
`README.md`, `Captures/`, `Tools/`. Базовая версия — 773 файла, ~77 МБ.

---

## 2. Как это работает

Фоновый процесс раз в 2 секунды смотрит `git status`. Если файлы изменились и
после последней правки прошло 5 секунд тишины — делает коммит с сообщением вида:

```
auto: 2026-11-13 17:02:11 — изменено файлов: 2

M  Assets/scripts/ButtonPress.cs
M  Assets/NewScene/SampleScene.unity
```

Правки, которые Unity записывает при импорте/пересохранении, тоже попадают в
историю — это нормально, откат всё равно работает по версиям.

---

## 3. Посмотреть историю

```powershell
cd "D:\Techpark distant"

# последние 30 версий
.\Tools\git-rollback.ps1 -List

# то же самое напрямую
git log --oneline -20

# что именно изменилось в версии
.\Tools\git-rollback.ps1 -Show 3f2a1b9

# подробный diff версии
git show 3f2a1b9 --stat
git show 3f2a1b9 -- Assets/scripts/ButtonPress.cs
```

---

## 4. Откат

### 4.1. Весь проект на 1 версию назад

```powershell
.\Tools\git-rollback.ps1 -UndoLast
```

Скрипт покажет, что изменится, спросит подтверждение, создаст страховочную
ветку `backup-ГГГГММДД-ЧЧММСС` и только потом откатит.

### 4.2. Весь проект на конкретную версию

```powershell
.\Tools\git-rollback.ps1 -RestoreTo 3f2a1b9 -Yes
```

### 4.3. Один файл / папка из предыдущей версии

```powershell
.\Tools\git-rollback.ps1 -RestoreFile "Assets/NewScene/SampleScene.unity"
.\Tools\git-rollback.ps1 -RestoreFile "Assets/scripts" -From baseline-2026-11-13
```

Файл возвращается в рабочую папку, авто-коммит сразу зафиксирует возврат
отдельным коммитом.

### 4.4. «Отменить откат»

Перед каждым жёстким откатом создаётся ветка `backup-*`:

```powershell
git branch                 # список веток, найти backup-...
.\Tools\git-rollback.ps1 -RestoreTo backup-20261113-170500 -Yes
```

---

## 5. Управление авто-коммитом

```powershell
# проверить, что процесс жив
Get-Content ".git\dsh-autocommit.pid"
Get-Content ".git\dsh-autocommit.log" -Tail 20

# перезапустить
.\Tools\install-git-autocommit.ps1

# разово закоммитить текущее состояние (например, после долгой паузы)
.\Tools\git-auto-commit.ps1 -Once

# полностью выключить автозапуск (история останется)
.\Tools\uninstall-git-autocommit.ps1

# вернуть автозапуск
.\Tools\install-git-autocommit.ps1
```

---

## 6. Важные предупреждения

1. **Syncthing.** Папка проекта синхронизируется между компьютерами, а `.git`
   — нет: в `.stignore` добавлена строка `/.git`. Синхронизировать сам
   репозиторий между машинами опасно (битые индексы и конфликты). История —
   локальная, на каждой машине своя.
2. **Не делайте `git reset --hard` вручную**, пока работает авто-коммит —
   незакоммиченные правки пропадут. Пользуйтесь `git-rollback.ps1`, он делает
   страховочную ветку.
3. **Большие бинарники.** Если появится большой ассет (сотни МБ), лучше
   заранее добавить его в `.gitignore` или подключить Git LFS, иначе репозиторий
   будет расти быстро. Текущий размер: `git count-objects -vH`.
4. **Перед массовыми переделками** (переименование папок, переустановка Unity)
   полезно сделать руками контрольную точку:
   ```powershell
   git add -A; git commit -m "checkpoint: перед переделкой X"
   git tag checkpoint-YYYYMMDD
   ```
5. Авто-коммит не трогает `git push` и не настроен на удалённый репозиторий —
   сеть не используется вообще.

---

## 7. Разрешение на запуск скриптов (ExecutionPolicy)

Чтобы `.\Tools\....ps1` запускались из PowerShell, политика запуска для
текущего пользователя выставлена в `RemoteSigned` (локальные скрипты
разрешены, скачанные из интернета — требуют подписи). Проверить:

```powershell
Get-ExecutionPolicy -List
```

Если политику сбросили (например, администратор домена) и скрипт не
запускается — либо вернуть её, либо запускать в обход:

```powershell
Set-ExecutionPolicy -Scope CurrentUser RemoteSigned
powershell -NoProfile -ExecutionPolicy Bypass -File ".\Tools\git-rollback.ps1" -List
```

Задача планировщика запускает авто-коммит с `-ExecutionPolicy Bypass`, поэтому
от этой настройки он не зависит.
