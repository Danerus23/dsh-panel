# hook-common.ps1 — ОБЩАЯ ЧАСТЬ локального хука CI (его зовут `tools\hook-pre-commit.ps1`
# и `tools\hook-selftest.ps1`).
#
#   . (Join-Path $PSScriptRoot 'hook-common.ps1')
#
# ЗАЧЕМ ОТДЕЛЬНЫМ ФАЙЛОМ. Решения «что гонять по этим путям» и «где пин SDK» нужны ДВУМ
# инструментам: самому хуку и его проверке. Если бы проверка повторяла правила у себя, она
# доказывала бы свою копию правил, а не хук: разошлись бы молча, и «зелено» перестало бы
# что-то значить. Поэтому правила живут ОДНИМ файлом, а проверка зовёт их отсюда же.
#
# ЭТО НЕ ИНСТРУМЕНТ: кодов возврата не имеет, файлов не пишет, ничего не запускает —
# только читает git и считает план.
#
# ⚠️ ПОЧЕМУ БЕЗ СИНТАКСИСА POWERSHELL 7. Хук может достаться и Windows PowerShell 5.1
# (в `.githooks\pre-commit` он запасной ход, когда `pwsh` не установлен). Поэтому здесь
# нет `??`, `?.`, тернарного `? :` и прочих новых конструкций: файл обязан разбираться
# пятёркой так же, как семёркой.

$ErrorActionPreference = 'Stop'

# ── КОРЕНЬ РЕПОЗИТОРИЯ ────────────────────────────────────────────────────────────────────
# Ищем ВВЕРХ по `DshPanel.slnx`, а не берём «папку на две выше»: так корень находится и когда
# хук зовут из подкаталога, и когда инструменты скопировали в другое место для проверки.
function Get-HookRepositoryRoot {
    param([string]$Start = '')

    if (-not $Start) { $Start = $PSScriptRoot }
    if (-not (Test-Path -LiteralPath $Start)) {
        throw ('нет каталога, откуда искать корень репозитория: ' + $Start)
    }

    $dir = (Resolve-Path -LiteralPath $Start).Path
    while ($dir) {
        if (Test-Path -LiteralPath (Join-Path $dir 'DshPanel.slnx')) { return $dir }
        $parent = Split-Path -Parent $dir
        if (-not $parent -or $parent -eq $dir) { break }
        $dir = $parent
    }

    throw ('не нашёл корень репозитория: искал DshPanel.slnx вверх от ' + $Start)
}

# ── ПИН SDK ──────────────────────────────────────────────────────────────────────────────
# ⚠️ ЗАЧЕМ ПИН, А НЕ «dotnet из PATH». На машине стоит SDK 10.0.404, а `packages.lock.json`
# обновлены под 10.0.403: `restore --locked-mode` на 404 честно падает NU1004, и хук краснел
# бы на ИСПРАВНОМ дереве — то есть стал бы шумом, который отключают. Замок поднимать нельзя
# (это отдельное решение), значит проверка обязана идти ТЕМ ЖЕ SDK, что и публичный конвейер:
# `upd-build\dotnet-10.0.403` (он лежит вне git и на новой машине ставится отдельно —
# команда установки названа в `docs\CI.md`).
#
# ⚠️ ОТСУТСТВИЕ ПИНА — ОТКАЗ, А НЕ ПРОПУСК. Тихий пропуск сборки выглядел бы зелёным хуком,
# который ничего не проверил; это ровно тот случай, ради которого написан `_standards\ci.md` §1.
function Resolve-HookSdk {
    param(
        [string]$Root,
        [string]$SdkDir = ''
    )

    if (-not $SdkDir) { $SdkDir = 'upd-build\dotnet-10.0.403' }
    if (-not [IO.Path]::IsPathRooted($SdkDir)) { $SdkDir = Join-Path $Root $SdkDir }
    $SdkDir = [IO.Path]::GetFullPath($SdkDir)

    $exe = Join-Path $SdkDir 'dotnet.exe'
    $ok = Test-Path -LiteralPath $exe

    $message = ''
    if (-not $ok) {
        $message = @(
            ('ПРОВЕРКА НЕ ЗАПУЩЕНА: нет пинованного SDK «' + $exe + '».')
            'Замки пакетов сняты под SDK 10.0.403; на другой версии `restore --locked-mode` даёт NU1004,'
            'и «пересобери, будут те же байты» перестаёт быть проверяемым обещанием.'
            'ЧТО СДЕЛАТЬ (одно из двух):'
            '  1) скачать SDK 10.0.403 в upd-build\dotnet-10.0.403 — команда в docs\CI.md §«Как включить»;'
            '  2) свой путь: git config hook.sdkDir <папка с dotnet.exe> (хук читает эту настройку).'
            'Тихого пропуска не будет: либо пинон есть, либо проверка не идёт и коммит закрыт.'
        ) -join [Environment]::NewLine
    }

    return [pscustomobject]@{
        Ok      = $ok
        Dir     = $SdkDir
        Exe     = $exe
        Message = $message
    }
}

# ── ЧТО ИЗМЕНЕНО (индекс git) ───────────────────────────────────────────────────────────
# `-c core.quotepath=false` — чтобы имена с кириллицей приходили КАК ЕСТЬ, а не `\320\272…`:
# иначе правило «тронут `src\`» не сработало бы на файле с русским именем.
#
# `--diff-filter=ACMRD` — не только «добавлено/изменено», но и УДАЛЕНО: удаление `.cs` ломает
# сборку ровно так же, как его правка, и пропустить его было бы дырой.
#
# Запасной ход на первый коммит (в репозитории ещё нет HEAD): `git ls-files --cached`.
function Get-HookStagedPaths {
    param([string]$Root)

    $out = & git -C $Root -c core.quotepath=false diff --cached --name-only --diff-filter=ACMRD 2>$null
    if ($LASTEXITCODE -ne 0) {
        $out = & git -C $Root -c core.quotepath=false ls-files --cached 2>$null
        if ($LASTEXITCODE -ne 0) { throw ('git не смог назвать изменённые файлы в ' + $Root) }
    }

    return @($out | Where-Object { $_ } | ForEach-Object { Normalize-HookPath $_ })
}

function Normalize-HookPath {
    param([string]$Path)

    $p = ($Path -replace '\\', '/')
    while ($p.StartsWith('./')) { $p = $p.Substring(2) }
    return $p
}

# ── ПЛАН: ЧТО ГОНЯТЬ ПО ЭТИМ ПУТЯМ ─────────────────────────────────────────────────────
# Правило простое и его надо знать целиком (оно же в `docs\CI.md`):
#   * СТОРОЖА — на ЛЮБУЮ правку: они дешёвые (секунды) и ловят то, чего сборка не видит:
#     кодировку/BOM, личные данные, паритет трёх CHANGELOG, потерю подстановок в словарях;
#   * СБОРКА + ТЕСТЫ C# — когда тронуты `src/DshPanel/`, `tests/`, файлы сборки/замков
#     (решение, замки, `global.json`, `NuGet.config`) ИЛИ web-пути паритета словарей
#     (`src/web/src/i18n.ts`, `words-overlay.json`): новый ключ без C#-свойства краснит SourceStringsTests.
#     Чистый web UI (`src/web` стили/компоненты/экраны/hooks/sw/e2e-спеки) C# не меняет —
#     сборка и тесты C# НЕ гоняются (это и был «ковровый перезапуск»: web-правка гоняла 2791 C#-тест ~4 мин).
#     Корректность web стерегут этапные ворота (`npm run check`, e2e) — в хук они не входят.
#   * `e2e`/`vitest` НЕ ВХОДЯТ НИКОГДА: 3–4 минуты на каждый коммит — это цена, за которую хук
#     отключают; они остаются этапными воротами (`docs\EVIDENCE.md`).
#
# Возвращает не только «да/нет», но и ПРИЧИНУ (какие пути её вызвали): печать плана — часть
# доказательства, по ней видно, что хук решил, а не «просто позеленел».
function Get-HookPlan {
    param([string[]]$Paths)

    $all = New-Object System.Collections.Generic.List[string]
    foreach ($raw in @($Paths)) {
        if (-not $raw) { continue }
        $all.Add((Normalize-HookPath $raw)) | Out-Null
    }

    # Каталоги, из-за которых нужна сборка: правка там меняет то, что компилируется или тестируется.
    $buildRoots = @('src/DshPanel/', 'tests/')
    # Файлы корня, от которых зависит сборка и замки (правка любого — повод собрать).
    $buildFiles = @(
        'DshPanel.slnx'
        'Directory.Build.props'
        'Directory.Build.targets'
        'Directory.Packages.props'
        'global.json'
        'NuGet.config'
        'packages.lock.json'
    )
    # Web-пути, влияющие на паритет словарей C# (новый ключ без C#-свойства = красный SourceStringsTests).
    $webDictPaths = @('src/web/src/i18n.ts', 'src/web/e2e/fixtures/words-overlay.json')
    $buildPaths = New-Object System.Collections.Generic.List[string]
    $guardOnly = New-Object System.Collections.Generic.List[string]
    $tests = $false

    foreach ($p in $all) {
        $hit = $false
        foreach ($root in $buildRoots) {
            if ($p.StartsWith($root, [StringComparison]::Ordinal)) { $hit = $true; break }
        }
        if (-not $hit) {
            foreach ($name in $buildFiles) {
                if ($p -eq $name) { $hit = $true; break }
            }
        }
        if (-not $hit) {
            foreach ($name in $webDictPaths) {
                if ($p -eq $name) { $hit = $true; break }
            }
        }

        if ($hit) {
            $buildPaths.Add($p) | Out-Null
            $tests = $true
        } else {
            $guardOnly.Add($p) | Out-Null
        }
    }

    $build = ($buildPaths.Count -gt 0)

    return [pscustomobject]@{
        Paths      = $all.ToArray()
        Build      = $build
        Tests      = ($build -and $tests)
        BuildPaths = $buildPaths.ToArray()
        GuardOnly  = $guardOnly.ToArray()
        Guards     = ($all.Count -gt 0)
    }
}

# ── ПЕЧАТЬ ───────────────────────────────────────────────────────────────────────────────
function Write-HookLine {
    param([string]$Text = '')
    Write-Host $Text
}

function Write-HookPlan {
    param($Plan)

    Write-HookLine '┌─ ЛОКАЛЬНЫЙ ХУК CI (pre-commit) ─────────────────────────────────────────'
    if (-not $Plan.Guards) {
        Write-HookLine '│ изменённых путей нет — проверять нечего'
        Write-HookLine '└──────────────────────────────────────────────────────────────────────────'
        return
    }

    Write-HookLine ('│ изменённых путей: ' + $Plan.Paths.Count)
    Write-HookLine '│ сторожа (кодировка · личные данные · CHANGELOG · словари): ДА'
    if ($Plan.Build) {
        Write-HookLine ('│ сборка (пин SDK): ДА — причина: ' + (($Plan.BuildPaths | Select-Object -First 6) -join ', ') +
            $(if ($Plan.BuildPaths.Count -gt 6) { ' и ещё ' + ($Plan.BuildPaths.Count - 6) } else { '' }))
        Write-HookLine ('│ dotnet test: ' + $(if ($Plan.Tests) { 'ДА — тронуты C#/тесты/словари' } else { 'НЕТ — сборка затронута, но код и тесты нет' }))
    } else {
        Write-HookLine '│ сборка (пин SDK): НЕТ — тронуты только документы, данные и обвязка'
        Write-HookLine '│ dotnet test: НЕТ'
    }
    Write-HookLine '│ e2e / vitest: НЕТ — они этапные ворота, не хук (docs\CI.md)'
    Write-HookLine '└──────────────────────────────────────────────────────────────────────────'
}

# ── ЗАПУСК ОДНОГО ШАГА ──────────────────────────────────────────────────────────────────
# Печатает заголовок, отдаёт вывод инструмента В КОНСОЛЬ ЦЕЛИКОМ (его не надо пересказывать:
# человек видит настоящий отказ, а не нашу выжимку), замеряет время и возвращает код.
function Invoke-HookStep {
    param(
        [string]$Title,
        [string]$Exe,
        [string[]]$Arguments = @(),
        [string]$WorkingDirectory = ''
    )

    Write-HookLine ''
    Write-HookLine ('▶ ' + $Title)
    if ($WorkingDirectory) { Write-HookLine ('  каталог: ' + $WorkingDirectory) }
    Write-HookLine ('  команда: ' + (Split-Path -Leaf $Exe) + ' ' + ($Arguments -join ' '))

    $watch = [Diagnostics.Stopwatch]::StartNew()

    # ⚠️ ВЫВОД СНИМАЕТСЯ В ПЕРЕМЕННУЮ И ПЕРЕПЕЧАТЫВАЕТСЯ, А НЕ ИДЁТ «НАПРЯМУЮ».
    # Это не стиль, а необходимость, найденная самотестом: когда хук зовут с ЗАХВАТОМ вывода
    # (`& pwsh -File hook ... | Out-String`), прямой stdout сторожей уходил МИМО захвата,
    # и проверка «находка называет файл» не видела НИЧЕГО — то есть теряла ровно то, чем
    # доказывается находка. Теперь строки проходят через поток самого хука.
    $lines = @()
    if ($WorkingDirectory) {
        Push-Location -LiteralPath $WorkingDirectory
        try { $lines = @(& $Exe @Arguments 2>&1) } finally { Pop-Location }
    } else {
        $lines = @(& $Exe @Arguments 2>&1)
    }
    $code = $LASTEXITCODE
    $watch.Stop()

    foreach ($line in $lines) { Write-HookLine ([string]$line) }

    $seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
    Write-HookLine ('  код ' + $code + ' за ' + $seconds + ' с')

    return [pscustomobject]@{
        Title   = $Title
        Code    = $code
        Seconds = $seconds
    }
}
