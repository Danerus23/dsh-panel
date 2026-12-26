using Avalonia.Controls;
using DshPanel.Backup;
using DshPanel.Restore;
using DshPanel.Shell;

namespace DshPanel.Views;

/// <summary>
/// ТАБЛИЦА «ЧТО ВЕРНЁМ» — то, что человек читает перед накатом.
///
/// Слова владельца 29.09.2026 (п. 32 <c>docs\DESIGN.md</c>): *«Что вернём, копия? Текст очень
/// неструктурированный, просто сплошной, и читать невозможно»*. Прежде план был ОДНИМ абзацем:
/// <c>RestorePlan.Summary()</c> склеивал выбранные группы через «; », и пять групп из шести
/// (пустых) занимали место, ничего не сообщая.
///
/// Приём тот же, что у таблицы готовых копий (п. 29, <see cref="BackupTableView"/>): строки идут
/// по ОБЩЕЙ сетке панели (<see cref="TableGrid"/> — тот же тонкий разделитель, тот же отступ,
/// те же подписи колонок из словаря), и «как выглядит строка» решается в одном месте.
///
/// ⚠️ **КОЛОНОК ДВЕ, А НЕ ЧЕТЫРЕ (t7, вид В, кадр `v-c`):** «Что» и «Итог». Прежние «Группа»,
/// «Куда ляжет» и «Файлов» ушли: «Группа» — слово из описи и человеку ничего не говорит, путь —
/// подробность, а не решение (он называется словами там, где НЕ совпал: <see cref="RestorePlan.Notes"/>),
/// а число файлов называет счётчик под таблицей. Владелец утвердил именно этот кадр.
///
/// Четыре правила, и каждое — про честность перед человеком:
///
/// 1. **Строки берутся из СТРУКТУРНЫХ данных плана** (<see cref="RestorePlan.Groups"/>, запись
///    <see cref="RestoreGroup"/>), а не разбором готового текста;
/// 2. **пустые группы (0 файлов) не показываются вовсе** — это и был главный источник «простыни»;
/// 3. **видно и то, что НЕ вернётся, и почему.** Группа с файлами, но без цели, — это «движок
///    не возвращаем: нет согласия», «ключи возвращаются только по отдельному согласию»: пропуск
///    без причины человек читает как потерю данных (правило v1);
/// 4. **итог — словами из плана**, а не пересказом: тот же текст человек читает в отчёте наката
///    и в режиме без окна, и второй формулировки у одного состояния быть не должно.
///
/// ⚠️ Чего здесь НЕТ: решений. Что можно и что нельзя, знает <see cref="RestoreEngine"/>; таблица
/// только раскладывает уже принятое по колонкам и ничего не считает заново.
/// </summary>
public static class RestoreTableView
{
    /// <summary>
    /// Ширины колонок: «Что» — больше (имена групп длинные и переносятся), «Итог» — остаток.
    ///
    /// ⚠️ Как и у таблицы копий, наименьшая ширина задаётся ЯЧЕЙКЕ, а не колонке: у каждой строки
    /// своя сетка, и `Auto` по содержимому выровнял бы шапку не над своими значениями.
    /// </summary>
    private const double WhatWidth = 236;

    private const double OutcomeWidth = 132;

    private static readonly GridLength[] Columns =
    {
        new(1.2, GridUnitType.Star),
        new(TableGrid.Gutter),
        new(1, GridUnitType.Star),
    };

    /// <summary>
    /// Группы, которые ВИДИТ ЧЕЛОВЕК: пустые (0 файлов) не показываются вовсе. Порядок — тот же,
    /// в каком группы лежат в описи архива: своя сортировка тут была бы вторым решением о том,
    /// что важнее, и разошлась бы с отчётом наката.
    /// </summary>
    public static IReadOnlyList<RestoreGroup> Rows(RestorePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        return plan.Groups.Where(group => group.Files > 0).ToList();
    }

    /// <summary>
    /// ЧТО ЗА ГРУППА — СЛОВАМИ ДЛЯ ЧЕЛОВЕКА (t7, кадр `v-c`). В описи группа зовётся префиксом
    /// архива (`dsh-home`, `keys/1-ssh`, хеш папки) — это адрес, а не имя: человеку он ничего
    /// не говорит. Имя берётся из вида группы (`RestoreGroup.Kind`) — тех же слов, какими
    /// состав копии называется при её создании (`BackupRoot*`), поэтому одно и то же дело
    /// в двух местах названо одинаково.
    ///
    /// ⚠️ Вид не записан (старая опись) — говорится ЗАПИСАННЫЙ префикс, а не выдуманное имя:
    /// лучше адрес, чем догадка о том, что за ним лежит.
    /// </summary>
    public static string Title(RestoreGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);

        return group.Kind switch
        {
            BackupRootKinds.DshHome => PanelStrings.BackupRootDshHome,
            BackupRootKinds.WorkingFolder => PanelStrings.BackupRootWorkingFolder,
            BackupRootKinds.Panel => PanelStrings.BackupRootPanel,
            BackupRootKinds.EnginePackages => PanelStrings.BackupRootEnginePackages,
            BackupRootKinds.EngineNode => PanelStrings.BackupRootNode,
            BackupRootKinds.KeyRing => PanelStrings.BackupRootKeys,
            _ => group.Prefix,
        };
    }

    /// <summary>
    /// ЧТО С ГРУППОЙ: «вернётся» — и примечание, если оно у неё есть (движок ляжет по своему
    /// месту, рабочая папка разошлась с настройкой и т. п.); иначе — СЛОВА ПРИЧИНЫ из плана.
    ///
    /// ⚠️ Причина берётся у плана, а не сочиняется здесь: тот же текст человек читает в отчёте
    /// наката и в режиме без окна. Пустая причина — не молчание: <see cref="PanelStrings.RestoreTableNotLands"/>
    /// называет состояние прямым словом.
    /// </summary>
    public static string Outcome(RestoreGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);

        if (!group.Selected)
        {
            return group.Note.Length > 0 ? group.Note : PanelStrings.RestoreTableNotLands;
        }

        return group.Note.Length > 0
            ? PanelStrings.RestoreTableLands + " · " + group.Note
            : PanelStrings.RestoreTableLands;
    }

    /// <summary>
    /// ИТОГ ПОД ТАБЛИЦЕЙ — короткая строка-счётчик, а не абзац: сколько файлов и в скольких
    /// группах вернётся, плюс — когда они есть — пропущенные по небезопасности записи.
    ///
    /// ⚠️ Считаются ФАЙЛЫ ВЫБРАННЫХ ГРУПП (<see cref="RestorePlan.RestoringFiles"/>), а не
    /// <see cref="RestorePlan.Files"/>: общее число по архиву включает группы, которые НЕ лягут,
    /// а рядом в таблице у них стоит «не вернётся» — и счётчик спорил бы со своими же строками.
    ///
    /// ⚠️ А ГРУППЫ считаются ПО СТРОКАМ ТАБЛИЦЫ (решение дирижёра 29.09.2026). Выбранная, но
    /// ПУСТАЯ группа в таблицу не попадает — и число, указывающее на строку, которой человек
    /// не видит, читается как ошибка.
    /// </summary>
    public static string Summary(RestorePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var lands = Rows(plan).Count(group => group.Selected);

        var text = string.Format(
            System.Globalization.CultureInfo.CurrentCulture,
            PanelStrings.RestoreTableSummaryFormat, plan.RestoringFiles, lands);

        return plan.UnsafeEntries > 0
            ? text + string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.RestorePlanUnsafeSkippedFormat, plan.UnsafeEntries)
            : text;
    }

    /// <summary>
    /// Наполнить сетку таблицей: строка заголовков колонок и по строке на каждую НЕПУСТУЮ группу.
    /// Сетка чистится целиком (<see cref="TableGrid.Prepare"/>): план пересобирается при смене
    /// галочек согласий, и накопление строк показало бы два плана сразу.
    /// </summary>
    public static void Fill(Grid target, RestorePlan plan)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(plan);

        TableGrid.Prepare(target, Columns);

        var line = 0;

        TableGrid.AddLine(
            target,
            line++,
            Columns.Length,
            new[]
            {
                (TableGrid.Header(PanelStrings.RestoreTableWhat, minWidth: WhatWidth), 0),
                (TableGrid.Header(PanelStrings.RestoreTableOutcome, minWidth: OutcomeWidth), 2),
            });

        foreach (var group in Rows(plan))
        {
            TableGrid.AddLine(
                target,
                line++,
                Columns.Length,
                new[]
                {
                    (TableGrid.Cell(Title(group), wrap: true, minWidth: WhatWidth), 0),
                    (TableGrid.Cell(Outcome(group), wrap: true, minWidth: OutcomeWidth), 2),
                });
        }
    }

    /// <summary>
    /// Строки таблицы в порядке отрисовки: ПЕРВАЯ — шапка колонок, дальше по строке на группу.
    /// Нужны проверкам: «строк ровно столько, сколько непустых групп» проверяется по настоящим
    /// органам окна, а не по числу в модели.
    /// </summary>
    public static IReadOnlyList<Border> Lines(Grid target)
    {
        ArgumentNullException.ThrowIfNull(target);

        return target.Children.OfType<Border>().ToList();
    }
}
