# hook-selftest.ps1 — ПРОВЕРКА САМОГО ХУКА: «он умеет падать».
#
#   pwsh -NoProfile -File .\tools\hook-selftest.ps1
#   pwsh -NoProfile -File .\tools\hook-selftest.ps1 -Quick     # без двух сборок (быстро, но неполно)
#
# ЗАЧЕМ. Правило проекта: «проверка, которая не может упасть, ничего не стоит». Хук, который
# печатает «ЗЕЛЕНО» и на сломанной сборке, и на личном пути, — это не ворота, а украшение.
# Поэтому здесь хук прогоняется на ПОДЛОЖЕННЫХ бедах, и каждая обязана дать КРАСНЫЙ код:
#
#   1) план по путям: только документы → сборки и тестов НЕТ; src\ → сборка и тесты ДА;
#   2) документы, полный прогон → ЗЕЛЕНО и БЕЗ сборки (это же и замер времени: секунды);
#   3) нарушение кодировки (`.ps1` без BOM и с LF) → КРАСНО с ИМЕНЕМ файла;
#   4) личный путь в тексте → КРАСНО с ИМЕНЕМ файла;
#   5) ОТСУТСТВИЕ ПИНА SDK → КРАСНО словами, а не тихий пропуск сборки;
#   6) ошибка сборки (подложенный `.cs`) → КРАСНО кодом компилятора;
#   7) правка src\ целиком → ЗЕЛЕНО: сборка пином + `dotnet test` (это второй замер времени).
#
# ⚠️ ПОДЛОЖЕННЫЕ ФАЙЛЫ ЖИВУТ СЕКУНДЫ И УБИРАЮТСЯ В `finally`. Дерево возвращается в то же
# состояние, в каком было: в конце сверяется `git status --porcelain` с исходным. Ничего не
# коммитится, индекс не трогается (`-Staged` — шов хука), `dist\`, `upd-build\` и данные
# владельца не читаются и не пишутся.
#
# ⚠️ ЛИЧНЫЙ ПУТЬ ДЛЯ ПРОВЕРКИ СОБИРАЕТСЯ ИЗ ЧАСТЕЙ В ПАМЯТИ (`C:\Users\` + имя пользователя),
# а не лежит литералом в этом файле: иначе сторож личных данных краснел бы на самом самотесте,
# и его пришлось бы «учить» исключению — то есть ослаблять.
#
# Коды: 0 — все опыты дали ожидаемое; 1 — хоть один нет (и это КРАСНО, а не «частично»).

[CmdletBinding()]
param(
    [string]$Root = '',
    [switch]$Quick
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

. (Join-Path $PSScriptRoot 'hook-common.ps1')

$repoRoot = $Root
if (-not $repoRoot) { $repoRoot = Get-HookRepositoryRoot -Start $PSScriptRoot }

$hostExe = (Get-Process -Id $PID).Path
$hook = Join-Path $repoRoot 'tools\hook-pre-commit.ps1'
if (-not (Test-Path -LiteralPath $hook)) { throw ('нет хука: ' + $hook) }

$script:Checks = New-Object System.Collections.Generic.List[object]
function Check([string]$What, [bool]$Ok, [string]$Detail = '') {
    $script:Checks.Add([pscustomobject]@{ What = $What; Ok = $Ok; Detail = $Detail })
    Write-Host ('  [' + $(if ($Ok) { 'ок' } else { 'ПРОВАЛ' }) + '] ' + $What + $(if ($Detail) { ' — ' + $Detail } else { '' }))
}

function Invoke-HookRun {
    param([string[]]$Staged = @(), [string[]]$Extra = @())

    $arguments = @('-NoProfile', '-File', $hook)
    if ($Staged.Count -gt 0) { $arguments += @('-Staged') + $Staged }
    if ($Extra.Count -gt 0) { $arguments += $Extra }

    $watch = [Diagnostics.Stopwatch]::StartNew()
    $output = & $hostExe @arguments 2>&1 | Out-String
    $code = $LASTEXITCODE
    $watch.Stop()

    return [pscustomobject]@{
        Code    = $code
        Output  = $output
        Seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
    }
}

function Get-StatusSnapshot {
    $lines = & git -C $repoRoot status --porcelain 2>$null
    return (@($lines | Where-Object { $_ }) -join "`n")
}

function New-Plant {
    param([string]$RelativePath, [string]$Text, [switch]$LfNoBom)

    $full = Join-Path $repoRoot $RelativePath
    $parent = Split-Path -Parent $full
    if ($parent -and -not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Force -Path $parent | Out-Null }

    $body = $Text -replace "`r`n", "`n"
    if (-not $LfNoBom) { $body = $body -replace "`n", "`r`n" }
    [IO.File]::WriteAllText($full, $body, (New-Object Text.UTF8Encoding($false)))
    return $full
}

Write-Host '# САМОТЕСТ ЛОКАЛЬНОГО ХУКА CI — «хук умеет падать»'
Write-Host ('  репозиторий: ' + $repoRoot)
Write-Host ('  хук: ' + $hook)
Write-Host ('  режим: ' + $(if ($Quick) { 'быстрый (без двух сборок)' } else { 'полный' }))
Write-Host ''

$statusBefore = Get-StatusSnapshot
$times = @{}

# ── 1. ПЛАН ПО ПУТЯМ ────────────────────────────────────────────────────────────────────
Write-Host '## 1. План по изменённым путям (решение принимается до запуска)'

$docs = Invoke-HookRun -Staged @('docs/CI.md') -Extra @('-PlanOnly')
$docsNoBuild = ($docs.Output -match 'сборка \(пин SDK\): НЕТ') -and ($docs.Output -match 'dotnet test: НЕТ')
Check 'документы: сборка НЕТ, тесты НЕТ' (($docs.Code -eq 0) -and $docsNoBuild) ('код ' + $docs.Code)

$src = Invoke-HookRun -Staged @('src/DshPanel/Program.cs') -Extra @('-PlanOnly')
$srcBuild = ($src.Output -match 'сборка \(пин SDK\): ДА') -and ($src.Output -match 'dotnet test: ДА')
Check 'src\: сборка ДА, тесты ДА' (($src.Code -eq 0) -and $srcBuild) ('код ' + $src.Code)

$web = Invoke-HookRun -Staged @('src/web/src/styles/app.css') -Extra @('-PlanOnly')
$webNoBuild = ($web.Output -match 'сборка \(пин SDK\): НЕТ') -and ($web.Output -match 'dotnet test: НЕТ')
Check 'web UI\: сборка НЕТ, тесты НЕТ (без C#-ковра)' (($web.Code -eq 0) -and $webNoBuild) ('код ' + $web.Code)

$webDict = Invoke-HookRun -Staged @('src/web/src/i18n.ts') -Extra @('-PlanOnly')
Check 'web i18n\: сборка ДА (паритет словарей C#)' (($webDict.Code -eq 0) -and ($webDict.Output -match 'сборка \(пин SDK\): ДА')) ('код ' + $webDict.Code)

$e2e = ($docs.Output -match 'e2e / vitest: НЕТ') -and ($src.Output -match 'e2e / vitest: НЕТ')
Check 'e2e и vitest в план не входят ни на документах, ни на src\' $e2e ''

$mix = Invoke-HookRun -Staged @('installer/dsh-panel.iss', 'release/tree/README.md') -Extra @('-PlanOnly')
Check 'installer\ и тексты выпуска: сборка НЕТ (сторожа да)' (($mix.Code -eq 0) -and ($mix.Output -match 'сборка \(пин SDK\): НЕТ')) ('код ' + $mix.Code)
Write-Host ''

# ── 2. ДОКУМЕНТЫ: ЗЕЛЕНО И БЕЗ СБОРКИ (замер времени) ─────────────────────────────────
Write-Host '## 2. Документы: полный прогон хука — зелено, сборки нет'
$green = Invoke-HookRun -Staged @('docs/CI.md')
$times['документы'] = $green.Seconds
Check 'документы: хук ЗЕЛЕНЫЙ' ($green.Code -eq 0) ('код ' + $green.Code + ' за ' + $green.Seconds + ' с')
Check 'документы: сборка не запускалась' ($green.Output -match 'сборка \(пин SDK\): НЕТ') ''
Check 'документы: вердикт «ХУК: ЗЕЛЕНО»' ($green.Output -match 'ХУК: ЗЕЛЕНО') ''
Write-Host ''

# ── 3. КОДИРОВКА ────────────────────────────────────────────────────────────────────────
Write-Host '## 3. Подложенное нарушение кодировки (.ps1 без BOM, концы строк LF)'
$encPlant = 'hook-selftest-bad-encoding.ps1'
$encFull = $null
try {
    # BOM нет по построению, строки — LF: ровно то, что ломает PowerShell 5.1 и что ловит сторож.
    $encFull = New-Plant -RelativePath $encPlant -Text "Write-Host 'подложенный файл: BOM нет, концы строк LF'`n" -LfNoBom
    $enc = Invoke-HookRun -Staged @($encPlant)
    Check 'кодировка: хук КРАСНЫЙ' ($enc.Code -ne 0) ('код ' + $enc.Code)
    Check 'кодировка: находка НАЗЫВАЕТ файл' ($enc.Output -match [regex]::Escape($encPlant)) ''
} finally {
    if ($encFull -and (Test-Path -LiteralPath $encFull)) { Remove-Item -LiteralPath $encFull -Force }
}
Check 'кодировка: подложенный файл убран' (-not (Test-Path -LiteralPath (Join-Path $repoRoot $encPlant))) ''
Write-Host ''

# ── 4. ЛИЧНЫЙ ПУТЬ ──────────────────────────────────────────────────────────────────────
Write-Host '## 4. Подложенный личный путь (строка собрана из частей в памяти)'
$perPlant = 'hook-selftest-bad-personal.txt'
$perFull = $null
try {
    $marker = 'C:\Users\' + $env:USERNAME + '\selftest'
    $perFull = New-Plant -RelativePath $perPlant -Text ('подложенный путь для самотеста: ' + $marker + "`n")
    $per = Invoke-HookRun -Staged @($perPlant)
    Check 'личный путь: хук КРАСНЫЙ' ($per.Code -ne 0) ('код ' + $per.Code)
    Check 'личный путь: находка НАЗЫВАЕТ файл' ($per.Output -match [regex]::Escape($perPlant)) ''
} finally {
    if ($perFull -and (Test-Path -LiteralPath $perFull)) { Remove-Item -LiteralPath $perFull -Force }
}
Check 'личный путь: подложенный файл убран' (-not (Test-Path -LiteralPath (Join-Path $repoRoot $perPlant))) ''
Write-Host ''

# ── 5. ОТСУТСТВИЕ ПИНА SDK ──────────────────────────────────────────────────────────────
Write-Host '## 5. Нет пинованного SDK — отказ словами, а не тихий пропуск сборки'
$noSdk = Invoke-HookRun -Staged @('src/DshPanel/Program.cs') -Extra @('-SdkDir', 'upd-build\dotnet-10.0.403-НЕТ-ТАКОГО')
Check 'нет пина: хук КРАСНЫЙ' ($noSdk.Code -ne 0) ('код ' + $noSdk.Code)
Check 'нет пина: сказано «ПРОВЕРКА НЕ ЗАПУЩЕНА»' ($noSdk.Output -match 'ПРОВЕРКА НЕ ЗАПУЩЕНА') ''
Check 'нет пина: названы ДВА выхода (скачать пин или hook.sdkDir)' (($noSdk.Output -match 'hook\.sdkDir') -and ($noSdk.Output -match 'dotnet-10\.0\.403')) ''
Check 'нет пина: сборка НЕ запускалась' ($noSdk.Output -notmatch 'восстановление пакетов по замкам') ''
Write-Host ''

# ── 6. ОШИБКА СБОРКИ ────────────────────────────────────────────────────────────────────
Write-Host '## 6. Подложенная ошибка сборки (файл .cs в src\ — он компилируется)'
$badPlant = 'src/DshPanel/HookSelftestBroken.cs'
$badFull = $null
try {
    $badFull = New-Plant -RelativePath $badPlant -Text @'
// Подложенный файл самотеста хука: он не должен дожить до конца прогона.
namespace DshPanel;

public sealed class HookSelftestBroken
{
    public int Value = ;
}
'@
    $bad = Invoke-HookRun -Staged @($badPlant)
    if ($bad.Code -eq 0) {
        Write-Host '  --- вывод хука (если он ЗЕЛЁНЫЙ — сборка не запускалась, вот почему):'
        (($bad.Output -split "`n") | Select-Object -First 14) | ForEach-Object { Write-Host ('    ' + $_) }
    }
    Check 'ошибка сборки: хук КРАСНЫЙ' ($bad.Code -ne 0) ('код ' + $bad.Code)
    Check 'ошибка сборки: назван код компилятора (CSxxxx)' ($bad.Output -match 'CS\d{3,4}') ''
    Check 'ошибка сборки: тесты не запускались по красной сборке' ($bad.Output -match 'тесты: НЕ ЗАПУСКАЛИСЬ') ''
} finally {
    if ($badFull -and (Test-Path -LiteralPath $badFull)) { Remove-Item -LiteralPath $badFull -Force }
}
Check 'ошибка сборки: подложенный файл убран' (-not (Test-Path -LiteralPath (Join-Path $repoRoot $badPlant))) ''
Write-Host ''

# ── 7. SRC ЦЕЛИКОМ: СБОРКА ПИНОМ + ТЕСТЫ (второй замер времени) ────────────────────────
if ($Quick) {
    Write-Host '## 7. Правка src\: ПРОПУЩЕНО (-Quick) — это НЕ проверено, а не «зелено»'
    Write-Host '  полный прогон: pwsh -NoProfile -File .\tools\hook-selftest.ps1'
} else {
    Write-Host '## 7. Правка src\: сборка пином SDK + dotnet test (полный гейт)'
    $full = Invoke-HookRun -Staged @('src/DshPanel/Program.cs')
    $times['src'] = $full.Seconds
    Check 'src\: хук ЗЕЛЕНЫЙ (сборка + тесты)' ($full.Code -eq 0) ('код ' + $full.Code + ' за ' + $full.Seconds + ' с')
    Check 'src\: сборка шла пином SDK' ($full.Output -match 'SDK: пин') ''
    Check 'src\: dotnet test запускался' ($full.Output -match 'тесты: dotnet test') ''
}
Write-Host ''

# ── 8. ДЕРЕВО ВОЗВРАЩЕНО ───────────────────────────────────────────────────────────────
Write-Host '## 8. Дерево после прогона — то же, что было'
$statusAfter = Get-StatusSnapshot
Check 'git status совпал с исходным (подложенных файлов не осталось)' ($statusAfter -eq $statusBefore) ''
Check 'хук не трогал индекс (в индексе пусто)' ((& git -C $repoRoot diff --cached --name-only 2>$null | Where-Object { $_ }).Count -eq 0) ''
Write-Host ''

$passed = @($script:Checks | Where-Object { $_.Ok }).Count
$allOk = ($passed -eq $script:Checks.Count)

Write-Host '── ИТОГ ──────────────────────────────────────────────────────────────────'
if ($times.ContainsKey('документы')) { Write-Host ('  время хука на правке ТОЛЬКО ДОКУМЕНТОВ: ' + $times['документы'] + ' с') }
if ($times.ContainsKey('src')) { Write-Host ('  время хука на правке src\ (сборка + тесты): ' + $times['src'] + ' с') }
Write-Host ('  проверок ' + $script:Checks.Count + ', прошло ' + $passed + ', провалилось ' + ($script:Checks.Count - $passed))
if (-not $allOk) {
    foreach ($c in $script:Checks) { if (-not $c.Ok) { Write-Host ('  ПРОВАЛ: ' + $c.What + ' — ' + $c.Detail) } }
}
Write-Host $(if ($allOk) { 'САМОТЕСТ ХУКА: ПРОЙДЕН' } else { 'САМОТЕСТ ХУКА: НЕ ПРОЙДЕН' })
exit $(if ($allOk) { 0 } else { 1 })
