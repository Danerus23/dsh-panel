# hook-pre-commit.ps1 — ЛОКАЛЬНЫЙ ХУК CI: проверка КАЖДОЙ правки по изменённым путям.
#
#   pwsh -NoProfile -File .\tools\hook-pre-commit.ps1
#   pwsh -NoProfile -File .\tools\hook-pre-commit.ps1 -PlanOnly
#   pwsh -NoProfile -File .\tools\hook-pre-commit.ps1 -Staged docs\CI.md   # ручной прогон по названным путям
#
# ЗОВЁТСЯ ИЗ `.githooks\pre-commit` — то есть САМИМ GIT при каждом коммите. Конфигурация лежит
# в репозитории, а не в личных настройках: включение — `git config core.hooksPath .githooks`
# (одна команда, её же ставит `docs\CI.md`).
#
# ЧТО ПРОВЕРЯЕТСЯ, ПО КАКИМ ПУТЯМ — решает `tools\hook-common.ps1` (`Get-HookPlan`), ОДНОЙ
# функцией на хук и на его проверку. Коротко:
#   * СТОРОЖА — на любую правку: кодировка (`check-encoding`), личные данные (`check-personal`),
#     паритет трёх CHANGELOG (`check-changelogs`), потери в словарях (`check-dictionaries`);
#   * СБОРКА + ТЕСТЫ — когда тронуты `src\`, `tests\` или файлы сборки/замков; сборка идёт
#     ПИНОМ SDK `upd-build\dotnet-10.0.403` (на 10.0.404 `restore --locked-mode` даёт NU1004);
#   * `e2e`/`vitest` НЕ ВХОДЯТ: они этапные ворота (`docs\EVIDENCE.md`), 3–4 минуты на коммит —
#     это цена, за которую хук отключают.
#
# ПОЧЕМУ КОДЫ ИМЕННО ТАКИЕ. Git считает коммит неудачным при любом ненулевом коде хука.
# `0` — зелено, `1` — КРАСНО (коммит закрыт). Исключение одно и оно документировано:
# `git commit --no-verify` — обход по решению человека, а не норма (`docs\CI.md` §«Исключения»).
#
# ЧЕГО ЭТОТ ХУК НЕ ДЕЛАЕТ, и это названо, а не забыто: не коммитит, не правит файлы (`-Fix`
# не зовёт), не читает данные владельца, не ходит в сеть, не трогает `dist\` и выпуск.

[CmdletBinding()]
param(
    # Корень репозитория. Пусто — ищется вверх по `DshPanel.slnx` (обычный случай).
    [string]$Root = '',

    # ⚠️ ШОВ ДЛЯ ПРОВЕРКИ, А НЕ РАБОЧИЙ РЕЖИМ. Git всегда передаёт пусто, и тогда пути берутся
    # из индекса (`git diff --cached`). Список нужен `tools\hook-selftest.ps1`: подложить беду
    # и прогнать хук, не трогая индекс и не мешая чужим правкам.
    [string[]]$Staged = @(),

    # Пин SDK. Пусто — `upd-build\dotnet-10.0.403`, либо git-настройка `hook.sdkDir`.
    [string]$SdkDir = '',

    # Только показать план (что было бы запущено) и выйти. Для проверок и для человека.
    [switch]$PlanOnly
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

. (Join-Path $PSScriptRoot 'hook-common.ps1')

$repoRoot = $Root
if (-not $repoRoot) { $repoRoot = Get-HookRepositoryRoot -Start $PSScriptRoot }

# Хост, которым запускать сторожей: тот же, чем запущен сам хук (pwsh или powershell 5.1).
$hostExe = (Get-Process -Id $PID).Path

# ── 1. ПУТИ ─────────────────────────────────────────────────────────────────────────────
$pathsSource = 'индекс git (git diff --cached)'
if ($Staged -and @($Staged).Count -gt 0) {
    $paths = @($Staged | ForEach-Object { Normalize-HookPath $_ })
    $pathsSource = 'переданы проверкой (-Staged), индекс не читался'
} else {
    $paths = @(Get-HookStagedPaths -Root $repoRoot)
}

$plan = Get-HookPlan -Paths $paths

Write-HookPlan -Plan $plan
if ($plan.Guards) { Write-HookLine ('│ источник путей: ' + $pathsSource) }
Write-HookLine ''

if ($PlanOnly) {
    Write-HookLine 'план показан, проверки не запускались (-PlanOnly)'
    exit 0
}
if (-not $plan.Guards) { exit 0 }

$results = New-Object System.Collections.Generic.List[object]
$failed = New-Object System.Collections.Generic.List[string]
$total = [Diagnostics.Stopwatch]::StartNew()

# ── 2. СТОРОЖА ──────────────────────────────────────────────────────────────────────────
# Коды сторожей проекта: 0 — чисто, 1 — НАЙДЕНО (красно), 2 — неприменимо (не зелено и не
# красно: печатаем вслух и идём дальше). Любой другой код — тоже красно: «проверка не
# отработала» нельзя выдавать за «проверила и всё хорошо».
function Invoke-HookGuard {
    param(
        [string]$Title,
        [string]$Script,
        [string[]]$Arguments = @()
    )

    $step = Invoke-HookStep -Title $Title -Exe $hostExe -Arguments (@('-NoProfile', '-File', $Script) + $Arguments) -WorkingDirectory $repoRoot
    $results.Add($step) | Out-Null

    if ($step.Code -eq 0) { return }
    if ($step.Code -eq 2) {
        Write-HookLine ('  НЕПРИМЕНИМО (код 2): ' + $Title + ' — это не «зелено», но и не находка')
        return
    }
    $failed.Add($Title + ' (код ' + $step.Code + ')') | Out-Null
}

Invoke-HookGuard -Title 'сторожа: кодировка (BOM, концы строк, управляющие символы)' `
    -Script (Join-Path $repoRoot 'tools\check-encoding.ps1') -Arguments @('-Root', $repoRoot)

Invoke-HookGuard -Title 'сторожа: личные данные (путь человека, имя машины, секреты)' `
    -Script (Join-Path $repoRoot 'tools\check-personal.ps1') -Arguments @('-Root', $repoRoot)

# CHANGELOG в приватном дереве лежат там, где их публикуют (`release\tree\`), а версия — в csproj.
# Поэтому сторожу называются ОБА: без `-Tree` он честно ответит «неприменимо» и НЕ проверит ничего.
$version = ''
$project = Join-Path $repoRoot 'src\DshPanel\DshPanel.csproj'
if (Test-Path -LiteralPath $project) {
    $found = [regex]::Matches((Get-Content -LiteralPath $project -Raw), '<Version>([^<]+)</Version>')
    if ($found.Count -gt 0) { $version = $found[0].Groups[1].Value.Trim() }
}
$releaseTree = Join-Path $repoRoot 'release\tree'
if ((Test-Path -LiteralPath $releaseTree) -and $version) {
    Invoke-HookGuard -Title 'сторожа: паритет трёх CHANGELOG и версия ' -Script (Join-Path $repoRoot 'tools\check-changelogs.ps1') `
        -Arguments @('-Tree', $releaseTree, '-Version', $version)
} else {
    Write-HookLine ''
    Write-HookLine '▶ сторожа: паритет трёх CHANGELOG — ПРОПУЩЕН'
    Write-HookLine ('  нет дерева выпуска или версии: release\tree=' + (Test-Path -LiteralPath $releaseTree) + ', версия «' + $version + '»')
    Write-HookLine '  это сказано вслух, а не выдано за проверку'
}

Invoke-HookGuard -Title 'сторожа: три словаря по смыслу (подстановки, кириллица в en/zh)' `
    -Script (Join-Path $repoRoot 'tools\check-dictionaries.ps1')

# ── 3. СБОРКА ПИНОМ SDK ────────────────────────────────────────────────────────────────
if ($plan.Build) {
    $sdkArg = $SdkDir
    if (-not $sdkArg) {
        # Настройка читается, только если ключом не задали: так проверка может подложить
        # «пина нет» и увидеть отказ, не трогая личные настройки git.
        $configured = & git -C $repoRoot config --get hook.sdkDir 2>$null
        if ($LASTEXITCODE -eq 0 -and $configured) { $sdkArg = ([string]$configured).Trim() }
    }

    $sdk = Resolve-HookSdk -Root $repoRoot -SdkDir $sdkArg
    if (-not $sdk.Ok) {
        Write-HookLine ''
        Write-HookLine $sdk.Message
        Write-HookLine ''
        Write-HookLine 'ХУК: КРАСНО — сборка не проверена (тихого пропуска нет)'
        exit 1
    }

    Write-HookLine ''
    Write-HookLine ('▶ SDK: пин «' + $sdk.Dir + '»')
    $sdkVersion = & $sdk.Exe --version
    Write-HookLine ('  dotnet --version: ' + ([string]$sdkVersion).Trim())
    Write-HookLine ('  в PATH этой проверки пин идёт ПЕРВЫМ: дочерние процессы видят тот же SDK')

    # Пин первым в PATH: restore/build порождают процессы, которые зовут `dotnet` по имени.
    $env:PATH = $sdk.Dir + ';' + $env:PATH
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:DOTNET_NOLOGO = '1'
    $env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'

    $restore = Invoke-HookStep -Title 'сборка: восстановление пакетов по замкам (restore --locked-mode)' `
        -Exe $sdk.Exe -Arguments @('restore', 'DshPanel.slnx', '--locked-mode') -WorkingDirectory $repoRoot
    $results.Add($restore) | Out-Null
    if ($restore.Code -ne 0) { $failed.Add('restore --locked-mode (код ' + $restore.Code + ')') | Out-Null }

    if ($restore.Code -eq 0) {
        $build = Invoke-HookStep -Title 'сборка: DshPanel.slnx Release (предупреждения = ошибки)' `
            -Exe $sdk.Exe -Arguments @('build', 'DshPanel.slnx', '-c', 'Release', '--no-restore') -WorkingDirectory $repoRoot
        $results.Add($build) | Out-Null
        if ($build.Code -ne 0) { $failed.Add('build Release (код ' + $build.Code + ')') | Out-Null }
    }

    if ($plan.Tests -and $failed.Count -eq 0) {
        $tests = Invoke-HookStep -Title 'тесты: dotnet test (три CHANGELOG и словари проверены выше)' `
            -Exe $sdk.Exe -Arguments @('test', 'tests\DshPanel.Tests\DshPanel.Tests.csproj', '-c', 'Release', '--no-build') -WorkingDirectory $repoRoot
        $results.Add($tests) | Out-Null
        if ($tests.Code -ne 0) { $failed.Add('dotnet test (код ' + $tests.Code + ')') | Out-Null }
    } elseif ($plan.Tests) {
        Write-HookLine ''
        Write-HookLine '▶ тесты: НЕ ЗАПУСКАЛИСЬ — сборка уже красная (гонять тесты по несобранному коду нечего)'
        Write-HookLine '  это НЕ «зелено»: красный вердикт уже есть выше'
    }
}

$total.Stop()
$seconds = [math]::Round($total.Elapsed.TotalSeconds, 1)

# ── 4. ВЕРДИКТ ─────────────────────────────────────────────────────────────────────────
Write-HookLine ''
foreach ($step in $results) {
    Write-HookLine ('  · ' + $step.Title + ' — код ' + $step.Code + ', ' + $step.Seconds + ' с')
}
Write-HookLine ('  всего: ' + $seconds + ' с')

if ($failed.Count -gt 0) {
    Write-HookLine ''
    Write-HookLine '╔══ ХУК: КРАСНО — КОММИТ ЗАКРЫТ ═══════════════════════════════════════════'
    foreach ($name in $failed) { Write-HookLine ('║ ' + $name) }
    Write-HookLine '║ Починить и закоммитить снова. Обход `git commit --no-verify` — исключение,'
    Write-HookLine '║ а не норма: он оставляет правку без проверки и требует записи в отчёте.'
    Write-HookLine '╚══════════════════════════════════════════════════════════════════════════'
    exit 1
}

Write-HookLine ''
Write-HookLine ('ХУК: ЗЕЛЕНО — проверено за ' + $seconds + ' с (проверок ' + $results.Count + ')')
exit 0
