using System;
using DshPanel.Server;
using DshPanel.Shell;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// F-605, решение владельца k6=B: «проверенного дерева по этому пути нет» — это НЕ приговор
/// работающему движку.
///
/// **От какого случая** (t40, `_team\bad-day\run\c2-ui-fix-plan.md` §5). Сверка шла по каталогу,
/// который панель не ставила: ни одного из 605 нужных путей на месте не нашлось — и окно говорило
/// «Сервер DSH повреждён… Работать он не будет» про РАБОТАЮЩИЙ движок из установки на машине.
/// Владелец выбрал (страница решений, k6=B): говорить, что проверенного дерева по этому пути нет
/// и работает установка на машине, показывать числа («0 из 605») и НЕ приговаривать.
///
/// **Почему проверка держит оба состояния.** «Не приговаривать» — это не «молчать всегда»:
/// дерево, которое действительно на месте и разошлось с проверенным набором, по-прежнему
/// повреждено, и слова о ремонте остаются. Иначе лечение F-605 выключило бы настоящую аварию.
/// </summary>
public class EngineHealthTests
{
    /// <summary>Сверка была: на месте НИ ОДНОГО из 605 нужных путей — 0 из 605 (случай F-605).</summary>
    private static EngineHealthReport Absent() => new(
        Checked: true,
        Ok: false,
        Version: "0.2.1-rc.2",
        Missing: 605,
        FirstMissing: "@agentclientprotocol/sdk",
        Numbers: "нет пакетов 605, других версий 0, лишних 0, этой машине не нужны 0")
    { Compared = 605 };

    /// <summary>Сверка была: дерево на месте, но три пакета разошлись (настоящая авария).</summary>
    private static EngineHealthReport Damaged() => new(
        Checked: true,
        Ok: false,
        Version: "0.2.1-rc.2",
        Missing: 3,
        FirstMissing: "cordis",
        Numbers: "нет пакетов 3, других версий 0, лишних 0, этой машине не нужны 78")
    { Compared = 605 };

    /// <summary>ПУСТОГО ДЕРЕВА НЕТ — И ЭТО НЕ «ПОВРЕЖДЁН»: слова о дереве, числа «0 из 605», без приговора.</summary>
    [Fact]
    public void Отсутствующее_дерево_говорит_что_его_нет_а_не_приговаривает()
    {
        var report = Absent();

        Assert.True(report.Checked);
        Assert.False(report.Ok);

        // Слова владельца (k6=B) — дословно из словаря, а не переписанные в проверке.
        Assert.Contains("проверенного дерева по этому пути нет", report.BrokenText, StringComparison.Ordinal);
        Assert.Contains("работает установка на машине", report.BrokenText, StringComparison.Ordinal);

        // Числа названы: «0 из 605» — иначе строка была бы отпиской.
        Assert.Contains("605", report.BrokenText, StringComparison.Ordinal);

        // И НИ ОДНОГО СЛОВА ПРИГОВОРА: работающий движок из установки на машине не «повреждён».
        Assert.DoesNotContain("повреждён", report.BrokenText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Работать он не будет", report.BrokenText, StringComparison.Ordinal);
    }

    /// <summary>«НЕ ПРИГОВАРИВАТЬ» НЕ ЗНАЧИТ «МОЛЧАТЬ»: разошедшееся дерево по-прежнему повреждено.</summary>
    [Fact]
    public void Разошедшееся_дерево_по_прежнему_повреждено_и_зовёт_переустановку()
    {
        var report = Damaged();

        Assert.Contains("повреждён", report.BrokenText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Переустановить", report.BrokenText, StringComparison.Ordinal);
        Assert.Contains("cordis", report.BrokenText, StringComparison.Ordinal);   // имя первого пакета — живо
        Assert.DoesNotContain("проверенного дерева по этому пути нет", report.BrokenText, StringComparison.Ordinal);
    }

    /// <summary>ТРЕТИЙ ОТВЕТ НЕ СМЕШИВАЕТСЯ С ПЕРВЫМИ ДВУМЯ: сверять не с чем — ни «цел», ни «повреждён».</summary>
    [Fact]
    public void Сверять_не_с_чем_остаётся_третьим_ответом()
    {
        var unknown = EngineHealthReport.Unknown;

        Assert.False(unknown.Checked);
        Assert.False(unknown.Ok);
        Assert.Equal(0, unknown.Compared);
    }

    /// <summary>
    /// ДВЕРЬ РЕМОНТА РЕШЕНИЕМ k6=B НЕ МЕНЯЕТСЯ: отсутствующее дерево по-прежнему требует ремонта
    /// (панель чинит СВОЁ дерево), но слова о нём честные. Это и есть граница решения:
    /// «не приговаривать» — про слова и тон, а не про выключение двери ремонта.
    /// </summary>
    [Fact]
    public void Отсутствующее_дерево_по_прежнему_требует_ремонта_но_слов_приговора_нет()
    {
        Assert.True(Absent().Broken);
        Assert.True(Damaged().Broken);
        Assert.Contains("проверенного дерева по этому пути нет", Absent().BrokenText, StringComparison.Ordinal);
    }
}
