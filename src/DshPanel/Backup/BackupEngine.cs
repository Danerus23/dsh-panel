using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using DshPanel.Isolation;
using DshPanel.Server;
using DshPanel.Shell;

namespace DshPanel.Backup;

/// <summary>Что и куда снимать.</summary>
/// <param name="ArchivePath">Путь архива. Выбирает человек, и это ЕГО выбор: копия уезжает на флешке.</param>
/// <param name="ServerRunning">
/// Работает ли сервер в момент копии. Названо вызывающим явно, а не угадано: сессии пишет живой
/// процесс, поэтому «копия на ходу» — это допущение, и оно должно быть названо
/// (`ROADMAP.md`, находка В2). Останавливать чужой сервер панель сама не станет — это решение
/// человека, и принимает его тот, кто зовёт копию.
/// </param>
/// <param name="SevenZipPath">
/// Чем писать: пусто — искать самим, <c>""</c> — только своими силами, путь — им и писать.
/// </param>
/// <param name="Verify">
/// Проверять ли архив сторонним валидатором (<c>7z t</c>). Оставлено отдельным решением, потому
/// что это единственная проверка, которая ЛОВИТ поломку: встроенный распаковщик .NET контрольные
/// суммы не сверяет, и замер поймал ровно такой случай (<c>docs\ARCHIVE-MEASUREMENT.md</c>).
/// </param>
public sealed record BackupRequest(
    string ArchivePath,
    bool ServerRunning = false,
    string? SevenZipPath = null,
    bool Verify = true);

/// <summary>Чем кончилась копия. <see cref="Notes"/> — пропуски и допущения, названные словами.</summary>
public sealed record BackupRunResult(
    bool Ok,
    string Error,
    string ArchivePath,
    long Bytes,
    int Files,
    long SourceBytes,
    ZipWriterKind Writer,
    string Reason,
    TimeSpan Took,
    bool Restricted,
    bool? Verified,
    IReadOnlyList<string> Notes,

    /// <summary>Состав сверен: файлов в готовом архиве столько же, сколько записано в описи (S19).</summary>
    bool CompositionChecked = false,

    /// <summary>Сколько файлов насчитано в ГОТОВОМ архиве — число для строки «сверена по составу».</summary>
    int CompositionFiles = 0,

    /// <summary>Запись отказала из-за нехватки места (S09): причина называется своими словами.</summary>
    bool DiskFull = false)
{
    /// <summary>
    /// Строка для отчёта и журнала. Путь показывается через маскировку, а «не проверено» никогда
    /// не выдаётся за «проверено»: <see cref="Verified"/> равный <c>null</c> — это «проверить нечем»,
    /// и он говорит об этом словами.
    /// </summary>
    public string Summary()
    {
        if (!Ok) return string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupNotTakenFormat, Error);

        var detail = string.Format(
            CultureInfo.CurrentCulture, PanelStrings.BackupEngineDoneFormat,
            BackupFormat.Size(Bytes), BackupFormat.Size(SourceBytes), Files,
            BackupFormat.Duration(Took), Reason);

        detail += Restricted
            ? PanelStrings.BackupRightsOwnerOnly
            : PanelStrings.BackupRightsOpenWarning;

        // ТРИ ИСХОДА ПРОВЕРКИ — ТРИ РАЗНЫХ СЛОВА (S19/§5 п. 9): «проверено 7-Zip», «сверено по
        // составу» и «не проверено» не сливаются в одно «готово». Второе — проверка БЕЗ 7-Zip:
        // число файлов в готовом архиве против числа в описи; она ловит оборванную запись.
        var text = Verified switch
        {
            // 7-Zip проверил — это единственное «проверена».
            true => string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BackupDoneCheckedFormat,
                detail + PanelStrings.BackupZipVerified),

            // Проверка была и НЕ прошла (результат отказа — отдельной строкой ниже).
            false => string.Format(
                CultureInfo.CurrentCulture, PanelStrings.BackupNotTakenFormat, PanelStrings.BackupZipBroken),

            // 7-Zip не было, но состав сверен: честное «сверена по составу», а не «проверена».
            _ => CompositionChecked
                ? string.Format(
                    CultureInfo.CurrentCulture, PanelStrings.BackupDoneCompositionFormat, CompositionFiles)
                  + " · " + detail
                : string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupDoneUncheckedFormat, detail)
                  + " · " + PanelStrings.BackupDoneUncheckedNote,
        };

        return Notes.Count == 0 ? text : text + " · " + string.Join(" · ", Notes);
    }
}

/// <summary>
/// СНЯТИЕ КОПИИ: список корней берётся у <see cref="BackupPlan"/>, дерево пишет
/// <see cref="ZipWriter"/> (через 7-Zip или своими силами), а здесь живёт то, что относится
/// к копии целиком, — **опись внутри архива**, **права только владельцу** и **проверка архива**.
///
/// Три вещи, каждая из которых выросла из чужого провала:
///
/// 1. **Опись внутри архива.** Копию уносят на флешке и передают человеку; опись рядом с архивом
///    теряется первой, и тогда в архиве остаётся набор каталогов, про который нельзя сказать
///    ни что это, ни куда раскладывать. Опись описывает **то, что в архив действительно легло**:
///    записи перечисляются из самого архива, а не из наших надежд.
/// 2. **Права только владельцу.** В архиве лежит <c>.credentials.yaml</c> с ключами агентов
///    и секретом подписи (находка В4, `ROADMAP.md`). Архив создаётся сразу закрытым: владелец
///    и SYSTEM — та же пара, которой v1 закрывала каталог ключей
///    (<c>dsh-tray\RestoreService.cs:Tighten</c>). SYSTEM — это сама система (том-копии,
///    антивирус), а не ещё один человек; другим учётным записям доступа нет.
/// 3. **Проверка архива.** Свой распаковщик .NET контрольных сумм не сверяет, поэтому «архив
///    открывается» не значит «архив цел». Ловит это только <c>7z t</c> — и копия, не прошедшая
///    проверку, копией не считается.
///
/// ⚠️ **Ссылки на каталоги (junction) в архив не кладутся содержимым** — они уезжают списком
/// в описи (<c>BackupManifest.Links</c>), потому что внутри ссылки записан абсолютный путь
/// машины-источника, и на другой машине он мёртв. Создаёт их заново накат
/// (<c>docs\ARCHIVE-MEASUREMENT.md</c>, находка 3).
///
/// ⚠️ **Чего здесь нет и почему.** Контрольных сумм по каждому файлу (<c>BackupFileEntry.Sha256</c>)
/// нет: у движка и Node это десятки тысяч файлов, а свой CRC уже лежит в zip. Считать SHA-256
/// значило бы прочитать всё дерево второй раз ради проверки, которую делает и распаковщик;
/// поле остаётся необязательным и пустым (так же, как в v1 для крупных файлов).
/// </summary>
public static class BackupEngine
{
    /// <summary>Имя панели в описи. Одно место на всю панель: <see cref="AppPaths.ProductFolder"/>.</summary>
    public const string AppValue = AppPaths.ProductFolder;

    /// <summary>
    /// Снимает полную копию по готовому плану.
    /// </summary>
    /// <param name="paths">Единственный источник путей панели: из него берётся файл ключей движка.</param>
    /// <param name="engine">Найденный движок — из него в опись уезжают версии движка, npm и pnpm.</param>
    public static BackupRunResult Run(
        BackupPlan plan,
        BackupRequest request,
        AppPaths paths,
        DshEngine? engine = null,
        Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(paths);

        var started = Stopwatch.StartNew();

        // Причину отказа называем ЗДЕСЬ и всегда непустой строкой (дефект Д2). Оба случая пустого
        // плана различны и названы по-разному: «не собрать по настоящей причине» — отказ,
        // а «корней нет вовсе» — это чистая машина, где копировать нечего. Пустая подстановка
        // («копию так не собрать: ») в отчёт не попадает ни при каком плане.
        if (!plan.Ok)
        {
            var why = plan.Error.Length > 0
                ? plan.Error
                : plan.NothingToLose
                    ? BackupPlan.NothingToLoseText
                    : PanelStrings.BackupPlanEmptyNoReason;

            return Failed(string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupCannotBuildFormat, why), request.ArchivePath, started.Elapsed, plan.Notes);
        }

        string full;
        try
        {
            full = Path.GetFullPath(request.ArchivePath);
        }
        catch (Exception exception)
        {
            return Failed(string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupArchivePathBrokenFormat, exception.Message), request.ArchivePath, started.Elapsed, plan.Notes);
        }

        var prepared = BackupPlanner.WithoutArchive(plan, full);
        var notes = new List<string>(prepared.Notes);

        if (request.ServerRunning)
        {
            notes.Add(PanelStrings.BackupEngineLiveCopyNote);
        }

        // КОНЕЧНОЕ ИМЯ ПОЯВЛЯЕТСЯ ТОЛЬКО ГОТОВЫМ (Н-2, задача t12). Пишем и проверяем под ВРЕМЕННЫМ
        // именем рядом, а конечное получаем ОДНИМ переименованием в самом конце.
        //
        // **От какого случая.** `7z a` переписывает архив на КАЖДЫЙ свой запуск (полная копия — это
        // несколько запусков: корни + опись), и под конечным именем файл исчезал и появлялся снова.
        // Замер наблюдателем за папкой копий 18.10.2026: **6 прогонов из 6** — по ДВА удаления
        // и ТРИ появления конечного имени за одну копию (окна по 2–20 мс). Всякий, кто смотрит
        // в папку в это время — окно копий, список копий, рядом идущая проверка, — видел
        // «копия есть… копии нет… опять есть», и честная копия выглядела пропавшей.
        // Временный хвост `.part` выбран так, чтобы файл НЕ попадал в перечни `dsh2-backup-*.zip`.
        var partial = full + PartialSuffix;
        var published = false;

        // ЗАПИСЬ — ВНУТРИ try (t15): гарантия уборки `.part` обязана накрывать участок ОТ САМОЙ
        // ЗАПИСИ, а не с первого её результата. Писатель может БРОСИТЬ (а не вернуть отказ), и тогда
        // `.part` остался бы — ровно та дырка, от которой заведён `finally`. Опись и путь 7-Zip живут
        // здесь же: они нужны только записи и проверке.
        try
        {
            // Здоровье сервера DSH считается ДО записи, в одной двери с описью: опись говорит
            // то, что было на момент снятия, а не то, что хотелось бы (S05).
            var manifest = BuildManifest(prepared, paths, engine, live: request.ServerRunning);
            var sevenZipPath = request.SevenZipPath ?? SevenZip.Find();

            var created = ZipWriter.Write(
                partial,
                prepared.Sources,
                sevenZipPath,
                ZipWriter.DefaultSkipDirectoryNames,
                progress,
                entries =>
                {
                    // Опись описывает то, что в архиве ЕСТЬ. Присваиваем, а не дописываем: при смене
                    // способа записи (7-Zip подвёл — пишем своими силами) дверь зовётся второй раз,
                    // и добавление повторов показало бы в описи дерево дважды.
                    manifest.TotalFiles = entries.Count;
                    manifest.TotalBytes = entries.Sum(entry => entry.Length);
                    manifest.Files = entries
                        .Select(entry => new BackupFileEntry { Path = entry.Name, Size = entry.Length })
                        .ToList();

                    // Ключи доступа — ПО ЗАПИСЯМ: у «копии для передачи» файла в архиве нет, и опись
                    // не должна утверждать обратное.
                    manifest.WithCredentials = CredentialsLanded(prepared, entries);

                    return JsonSerializer.Serialize(manifest, BackupManifest.WriteOptions);
                });

            if (!created.Ok)
            {
                return Failed(created.Error, full, created.Took, notes);
            }

            var restricted = RestrictToOwner(partial);
            if (!restricted.Ok)
            {
                notes.Add(string.Format(CultureInfo.CurrentCulture, PanelStrings.BackupRightsNotRestrictedFormat, restricted.Reason));
            }

            bool? verified = null;
            if (request.Verify)
            {
                if (string.IsNullOrWhiteSpace(sevenZipPath))
                {
                    notes.Add(PanelStrings.BackupNoVerifier);
                }
                else
                {
                    // Проверяем ГОТОВЫЙ файл до переименования: конечное имя не должно появиться,
                    // пока архив не проверен (Н-2, t12).
                    var check = SevenZip.Verify(sevenZipPath, partial);
                    verified = check.Ok;

                    if (!check.Ok)
                    {
                        return new BackupRunResult(
                            false,
                            string.Format(
                                CultureInfo.CurrentCulture, PanelStrings.BackupVerifyFailedFormat,
                                Short(check.Output), DisplayMask.Path(full)),
                            full, created.Bytes, created.Files, created.SourceBytes, created.Writer, created.Reason,
                            created.Took, restricted.Ok, false, notes);
                    }
                }
            }

            // ПУБЛИКАЦИЯ: единственное место, где появляется конечное имя. Переименование в пределах
            // одной папки — одна операция, и наблюдатель увидит копию РОВНО ОДИН РАЗ.
            try
            {
                File.Move(partial, full, overwrite: true);
                published = true;
            }
            catch (Exception exception)
            {
                // Нехватка места бывает и на публикации: тогда причина называется своими
                // словами, а не текстом системы (S09).
                return Failed(
                    string.Format(
                        CultureInfo.CurrentCulture, PanelStrings.ZipCreateFailedFormat,
                        DisplayMask.Path(full), exception.Message),
                    full,
                    started.Elapsed,
                    notes,
                    diskFull: DiskSpace.IsFull(exception));
            }

            // СВЕРКА СОСТАВА БЕЗ 7-Zip (S19): перечитываем ГОТОВЫЙ архив и сверяем число файлов
            // с описью. Контрольных сумм она не заменяет, но ловит оборванную запись и
            // потерянные записи — и то, что проверено, можно назвать человеку.
            // В архиве лежит ещё и САМА ОПИСЬ — она запись архива, но не файл данных (ZipWriter
            // считает её так же). Поэтому сравниваем данные: всего записей минус одна опись.
            var archiveEntries = ZipWriter.CountFileEntries(full);
            var compositionFiles = archiveEntries > 0 ? archiveEntries - 1 : 0;
            var compositionOk = archiveEntries > 0 && compositionFiles == manifest.Files.Count;

            return new BackupRunResult(
                true, string.Empty, full, created.Bytes, created.Files, created.SourceBytes, created.Writer,
                created.Reason, created.Took, restricted.Ok, verified, notes,
                CompositionChecked: compositionOk, CompositionFiles: compositionFiles);
        }
        finally
        {
            // ГАРАНТИЯ ПОСТРОЕНИЯ, а не список мест (t14, замечание владельца): что бы ни случилось —
            // писатель отказал (!created.Ok), не прошла проверка 7z t, не удалось переименование,
            // или что-то бросило исключение, — временного файла не остаётся, а конечного имени без
            // готового архива не появляется никогда. Именно поэтому уборка здесь ОДНА, а не при
            // каждом отказе по отдельности: список мест однажды забыл бы новое.
            if (!published) DropPartial(partial);
        }
    }

    /// <summary>Хвост временного имени архива: `&lt;конечное имя&gt;.part` (Н-2, t12).</summary>
    private const string PartialSuffix = ".part";

    /// <summary>
    /// Убрать недоделанный архив. Он НЕ остаётся под конечным именем ни при каком отказе: файл
    /// с именем копии, который копией не является, хуже, чем отсутствие файла, — человек (и накат)
    /// принял бы его за копию. Причина отказа при этом названа в отчёте и журнале.
    /// </summary>
    private static void DropPartial(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Недописанный архив не предмет проверки: его не убрали — скажет о себе место копий.
        }
    }

    // --- опись ---------------------------------------------------------------

    /// <summary>
    /// ЕСТЬ ЛИ ФАЙЛЫ ДВИЖКА В КОПИИ ПО ЭТОМУ ПЛАНУ (DEF-217) — по СОСТАВУ, а не по виду группы:
    /// либо он едет своей группой (<see cref="BackupRootKinds.IsEngine"/>), либо его пакет лежит
    /// внутри другой группы (в изолированном прогоне — внутри группы панели). Во втором случае
    /// отдельной группы движка нет, но файлы движка в копии есть, и версия обязана это знать.
    /// </summary>
    public static bool EngineInPlan(BackupPlan plan, DshEngine? engine)
    {
        ArgumentNullException.ThrowIfNull(plan);

        if (engine is null) return false;
        if (plan.Roots.Any(root => BackupRootKinds.IsEngine(root.Kind))) return true;

        var npm = BackupPlanner.NpmDirectory(engine);
        return npm is not null && plan.Roots.Any(root => BackupPlanner.IsInside(npm, root.Directory));
    }

    private static BackupManifest BuildManifest(BackupPlan plan, AppPaths paths, DshEngine? engine, bool live)
    {
        // WithEngine — про ОТДЕЛЬНУЮ группу движка (как и было): движок внутри группы панели
        // отдельной группой не идёт, и его наличие в копии несёт versions (DEF-217), а не флаг.
        var withEngine = plan.Roots.Any(root => BackupRootKinds.IsEngine(root.Kind));

        var manifest = new BackupManifest
        {
            CreatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            App = AppValue,
            AppVersion = typeof(BackupEngine).Assembly.GetName().Version?.ToString() ?? string.Empty,
            Machine = Environment.MachineName,
            User = Environment.UserName,
            Windows = Environment.OSVersion.VersionString,
            WithEngine = withEngine,
            WithSessions = plan.Roots.Any(root => root.Kind == BackupRootKind.DshHome),

            // Заполняется ПО ЗАПИСЯМ АРХИВА в двери описи (см. ниже): до записи честного ответа
            // нет. Так «копия для передачи», из которой файл ключей исключён, не станет утверждать
            // в описи, что ключи в ней есть, — иначе накат ждал бы ключ, которого нет.
            WithCredentials = false,
        };

        // ЗДОРОВЬЕ СЕРВЕРА DSH НА МОМЕНТ СНЯТИЯ (S05). Сверка — ТА ЖЕ дверь, что у старта и наката
        // (`EngineHealth.Check`): своих правил здесь нет, иначе опись и окно решили бы по-разному.
        // Отдельный случай — BROKEN: копия снимается, но она НЕ СПАСЕНИЕ, и это сказано в описи.
        var health = EngineHealth.Check(paths.EngineDir, paths.StateDir);
        manifest.EngineChecked = health.Checked;
        manifest.EngineBroken = health.Broken;
        manifest.EngineMissing = health.Missing;
        manifest.EngineFirstMissing = health.FirstMissing;

        // ЧУЖОЙ СЕРВЕР (S02): движок нашёлся, но лежит ВНЕ папки панели — его ставил не панель
        // и не проверяла. Флаг считается по пути, а не по слову вызывающего.
        manifest.EngineForeign =
            engine is not null && !OwnEngine.IsOwnBinPath(engine.BinPath, paths.EngineDir);

        manifest.LiveCopy = live;
        foreach (var root in plan.Roots)
        {
            manifest.Paths[root.Prefix] = root.Directory;

            // Вид группы: без него накат на другой машине не знает, куда раскладывать
            // (в описи лежат пути машины-источника).
            manifest.Kinds[root.Prefix] = BackupRootKinds.Token(root.Kind);

            foreach (var link in ZipWriter.LinkDirectories(root.Source, ZipWriter.DefaultSkipDirectoryNames))
            {
                manifest.Links.Add(new BackupLink
                {
                    Path = root.Prefix + "/" + Path.GetRelativePath(root.Directory, link).Replace('\\', '/'),
                    Target = LinkTarget(link),
                });
            }
        }

        // ВЕРСИЯ ПИШЕТСЯ, ТОЛЬКО ЕСЛИ ДВИЖОК ДЕЙСТВИТЕЛЬНО В КОПИИ (t26, F3). Прежде версия бралась
        // у найденного движка даже тогда, когда его группу в копию не взяли (изолированный прогон,
        // машинная установка без права): накат читал «копия снята сервером DSH X — той же версии»
        // и предлагал «поставить ту же», хотя внутри архива движка нет. Теперь ноль версий = «движка
        // в копии нет», и VersionNote говорит именно это.
        FillVersions(manifest, plan, engine, paths);
        return manifest;
    }

    /// <summary>
    /// Есть ли в архиве файл ключей доступа. Считается ПО ЗАПИСЯМ, а не по «файл есть на диске»:
    /// у «копии для передачи» его в архиве нет, и опись не должна утверждать обратное — иначе
    /// накат ждал бы ключ, которого нет.
    ///
    /// Группа берётся та, что снята с домашнего каталога движка, а путь сверяется ЦЕЛИКОМ:
    /// одноимённый файл в рабочей папке — не наш ключ, и о ключах он ничего не говорит.
    /// </summary>
    private static bool CredentialsLanded(BackupPlan plan, IReadOnlyList<ZipEntry> entries)
    {
        var home = plan.Roots.FirstOrDefault(root => root.Kind == BackupRootKind.DshHome);
        if (home is null) return false;

        var wanted = ZipLayout.NormalizePrefix(home.Prefix) + "/" + AppPaths.CredentialsFileName;

        return entries.Any(entry => string.Equals(
            ZipReader.Normalize(entry.Name), wanted, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Версии, которые читаются ИЗ ФАЙЛОВ: движок, npm и pnpm.
    ///
    /// ⚠️ Версий node и dotnet здесь нет намеренно: их негде прочитать файлом, а спрашивать
    /// у программ значило бы запускать чужие процессы во время копии. v1 так делала; в 2.0
    /// это названо, а не унаследовано молча.
    /// </summary>
    private static void FillVersions(BackupManifest manifest, BackupPlan plan, DshEngine? engine, AppPaths paths)
    {
        // ДВИЖКА В КОПИИ НЕТ — И ВЕРСИИ ЕГО В ОПИСИ НЕТ (t26, F3). Иначе накат читает версию
        // машинной установки как «движок внутри» и сравнивает её с той, что стоит сейчас.
        // ДВИЖКА В КОПИИ НЕТ — И ВЕРСИИ ЕГО В ОПИСИ НЕТ (t26, F3). Иначе накат читает версию
        // машинной установки как «движок внутри» и сравнивает её с той, что стоит сейчас.
        // Состав берётся по плану (DEF-217): движок может ехать и внутри группы панели.
        if (engine is null || !EngineInPlan(plan, engine)) return;

        var npm = BackupPlanner.NpmDirectory(engine);
        if (npm is null) return;

        // ВСТРОЕННЫЙ ДВИЖОК (свой, под engineDir) — ВЕРСИЯ ИЗ ЗАМКА (DEF-217): папка версии
        // названа по замку, для этой версии есть проверенный набор. Прежде версия бралась
        // только из package.json, а у движка внутри группы панели не бралась вовсе.
        var ownVersion = OwnEngine.VersionFolder(engine.BinPath, paths.EngineDir);
        if (ownVersion.Length > 0 && EngineTreeLocks.Load().Has(ownVersion))
            manifest.Versions["dsh"] = ownVersion;
        else
            Put(manifest, "dsh", Path.Combine(npm, "node_modules", "@deepseek-ai", "dsh"));

        // Пакеты глобальной установки лежат ПОД каталогом, который мы кладём в копию:
        // `%APPDATA%\npm\node_modules\@deepseek-ai\dsh`.
        Put(manifest, "npm", Path.Combine(npm, "node_modules", "npm"));
        Put(manifest, "pnpm", Path.Combine(npm, "node_modules", "pnpm"));
    }

    /// <summary>
    /// Версия движка, который стоит на машине СЕЙЧАС, — тем же способом, каким она попадает в опись
    /// (<see cref="FillVersions"/>): собирается пустая опись, и в неё кладётся ровно одна запись.
    ///
    /// Зачем снаружи: находка В5 (<c>docs\ROADMAP.md</c>) — копию, снятую одной версией движка,
    /// другая версия может не открыть. Человеку это надо сказать ДО наката, а для этого нужно
    /// сравнить версию из описи с ТЕКУЩЕЙ. Второго способа узнать версию в панели нет и быть
    /// не должно: путь к установке знает <see cref="BackupPlanner.NpmDirectory"/>, и он один.
    /// </summary>
    public static string InstalledVersion(DshEngine? engine)
    {
        var npm = engine is null ? null : BackupPlanner.NpmDirectory(engine);
        if (npm is null) return string.Empty;

        var probe = new BackupManifest();
        Put(probe, "dsh", Path.Combine(npm, "node_modules", "@deepseek-ai", "dsh"));

        return probe.Versions.TryGetValue("dsh", out var version) ? version : string.Empty;
    }

    private static void Put(BackupManifest manifest, string name, string packageDirectory)
    {
        try
        {
            var path = Path.Combine(packageDirectory, "package.json");
            if (!File.Exists(path)) return;

            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.TryGetProperty("version", out var version))
                manifest.Versions[name] = version.GetString() ?? string.Empty;
        }
        catch
        {
            // Версия — вспомогательная часть описи: без неё копия всё равно годится.
        }
    }

    private static string LinkTarget(string directory)
    {
        try
        {
            return new DirectoryInfo(directory).LinkTarget ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    // --- права ---------------------------------------------------------------

    /// <summary>
    /// Чем кончилось закрытие прав. <see cref="Ok"/> — получилось ли; <see cref="Reason"/> — что
    /// именно не удалось, словами.
    ///
    /// Отдельная запись, а не <c>bool</c>, по тому же правилу, что у находки В6 и дефекта Д6:
    /// причина обязана доехать до человека. До 26.09.2026 отказ был одним <c>false</c>, и отчёт
    /// говорил «ключи не закрыты» без единого слова о том, что случилось.
    /// </summary>
    public sealed record RestrictResult(bool Ok, string Reason)
    {
        public static readonly RestrictResult Done = new(true, string.Empty);

        public static RestrictResult Failed(string reason) => new(false, reason);
    }

    /// <summary>
    /// Закрывает ФАЙЛ (архив) или КАТАЛОГ (восстановленный каталог ключей) на владельца и SYSTEM:
    /// снимает наследование и оставляет ровно эти две учётные записи.
    ///
    /// ⚠️ **Правила НАСЛЕДУЮТСЯ детьми, и это не украшение** (дефект Д8, найден прогоном на живом
    /// носителе 26.09.2026). Прежняя редакция ставила правила без флагов наследования
    /// (<c>InheritanceFlags.None</c>) и применяла их к каталогу с <c>preserveInheritance: false</c>.
    /// Windows в этом случае снимает у детей ВСЁ унаследованное, а новых наследуемых правил
    /// у каталога нет — итог: у восстановленных файлов ключей **пустой список доступа**,
    /// и владелец не может прочитать собственный ключ (следующий накат падал на предохранительной
    /// копии: «Access to the path … is denied»). Проверка этого не видела, потому что смотрела
    /// КАТАЛОГ, а страдал ФАЙЛ.
    ///
    /// Поэтому: правила объявляются наследуемыми (<c>ContainerInherit | ObjectInherit</c>),
    /// а КАТАЛОГ дополнительно закрывается вместе со своим содержимым — повторным применением
    /// тех же правил к детям. Без второго шага уже разложенные файлы остались бы без доступа:
    /// снятие наследования у родителей не даёт детям доступа задним числом.
    ///
    /// Возвращает <see cref="RestrictResult"/>: <c>false</c> значит «закрыть не удалось», и об этом
    /// вызывающий обязан сказать человеку, а не считать копию с ключами безопасной.
    ///
    /// Каталог закрывается тем же правилом, что и архив, и это не расширение «на всякий случай»:
    /// в v1 накат закрывал восстановленные каталоги ключей на владельца, а у нас ключи возвращаются
    /// **по согласию**, то есть каталог с приватными ключами появляется на диске — и он обязан быть
    /// закрыт так же, как закрыт сам архив (находка В4, `ROADMAP.md`).
    ///
    /// Права ставятся средствами платформы, а не через <c>icacls</c>, как в v1: чужой процесс
    /// ради двух строк — лишняя зависимость, а его вывод ещё и локализован (v1 поэтому и
    /// передавала ему SID числами).
    /// </summary>
    public static RestrictResult RestrictToOwner(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return RestrictResult.Failed(PanelStrings.BackupPathNotSet);

        try
        {
            if (OperatingSystem.IsWindows())
            {
                var user = WindowsIdentity.GetCurrent().User;
                if (user is null) return RestrictResult.Failed(PanelStrings.BackupUserUnknown);

                var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);

                // У каталога и файла правило одно, а объекты разные — отсюда две ветви.
                var isDirectory = Directory.Exists(path);
                if (!isDirectory && !File.Exists(path))
                    return RestrictResult.Failed(PanelStrings.BackupPathMissing);

                // Наследуемость — ТОЛЬКО у каталога: у файла детей не бывает, и объявлять её там
                // значило бы писать в права то, чего в них нет.
                var inherit = isDirectory ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None;

                if (isDirectory)
                {
                    var security = new DirectorySecurity();
                    security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                    security.AddAccessRule(new FileSystemAccessRule(
                        user, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
                    security.AddAccessRule(new FileSystemAccessRule(
                        system, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));

                    new DirectoryInfo(path).SetAccessControl(security);

                    // Дети: снятие наследования у родителя НЕ даёт им доступа задним числом, поэтому
                    // то же правило применяется к содержимому — иначе файлы остались бы с пустым DACL.
                    GiveChildren(path, user, system, inherit);
                    return RestrictResult.Done;
                }

                var file = new FileSecurity();
                file.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                file.AddAccessRule(new FileSystemAccessRule(
                    user, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
                file.AddAccessRule(new FileSystemAccessRule(
                    system, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));

                new FileInfo(path).SetAccessControl(file);
                return RestrictResult.Done;
            }

            // На других системах правило то же, выражено их способом.
            if (Directory.Exists(path))
            {
                File.SetUnixFileMode(
                    path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                return RestrictResult.Done;
            }

            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            return RestrictResult.Done;
        }
        catch (Exception error)
        {
            // Причина называется словами (дефект Д8): «закрыть не удалось» без неё человеку
            // не говорит ничего — он не знает, что именно поправить.
            return RestrictResult.Failed($"{error.GetType().Name}: {error.Message}");
        }
    }

    /// <summary>
    /// Отдаёт детям каталога то же правило, что стоит на нём самом, — и спускается глубже.
    ///
    /// Нужно потому, что снятие наследования у родителя действует ВПЕРЁД: файл, у которого доступ
    /// был унаследован, теряет его и остаётся с пустым списком доступа. У восстановленного каталога
    /// ключей файлы уже лежат, значит их надо закрыть тем же правилом явно.
    ///
    /// Идём ЗВЕНЬЯМИ и не следуем по ссылкам: рекурсивный обход по дереву со ссылкой внутри —
    /// известный способ уйти не туда (правило проекта). Ссылка здесь маловероятна, но цена ошибки
    /// несоразмерна: под ссылкой лежит чужой каталог.
    ///
    /// <see cref="SupportedOSPlatformAttribute"/> здесь не украшение: средства доступа к спискам
    /// доступа существуют только на Windows, и без пометки сборка даёт предупреждения о платформе
    /// (а правило проекта — ноль предупреждений). Вызывается только из ветви <c>IsWindows</c>.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static void GiveChildren(string directory, SecurityIdentifier user, SecurityIdentifier system, InheritanceFlags inherit)
    {
        foreach (var child in Directory.EnumerateFileSystemEntries(directory))
        {
            var isLink = false;
            try
            {
                isLink = (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                // Атрибуты не прочитать — считаем обычным: ниже это выяснится само.
            }

            if (isLink) continue;

            if (Directory.Exists(child))
            {
                var security = new DirectorySecurity();
                security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                security.AddAccessRule(new FileSystemAccessRule(
                    user, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
                security.AddAccessRule(new FileSystemAccessRule(
                    system, FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));

                new DirectoryInfo(child).SetAccessControl(security);
                GiveChildren(child, user, system, inherit);
                continue;
            }

            var file = new FileSecurity();
            file.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            file.AddAccessRule(new FileSystemAccessRule(
                user, FileSystemRights.FullControl, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));
            file.AddAccessRule(new FileSystemAccessRule(
                system, FileSystemRights.FullControl, InheritanceFlags.None, PropagationFlags.None, AccessControlType.Allow));

            new FileInfo(child).SetAccessControl(file);
        }
    }

    // --- мелочи --------------------------------------------------------------

    private static BackupRunResult Failed(
        string error, string archivePath, TimeSpan took, IReadOnlyList<string> notes, bool diskFull = false) =>
        new(false, error, archivePath, 0, 0, 0, ZipWriterKind.BuiltIn, string.Empty, took, false, null, notes,
            DiskFull: diskFull);

    /// <summary>
    /// Вывод чужой программы в строку отчёта: обрезаем и маскируем — в нём есть путь архива,
    /// а показать его в журнале без маскировки значит вынести имя пользователя (красная линия 7).
    /// </summary>
    private static string Short(string? output)
    {
        var text = (output ?? string.Empty).Trim();
        if (text.Length == 0) return PanelStrings.BackupReasonUnnamed;

        text = DisplayMask.Path(text.Replace('\r', ' ').Replace('\n', ' '));
        return text.Length <= 300 ? text : text[..300] + "…";
    }
}
