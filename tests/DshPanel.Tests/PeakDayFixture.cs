using System.Collections.Generic;
using DshPanel.Agents;

namespace DshPanel.Tests;

/// <summary>
/// ПРОФИЛЬ, У КОТОРОГО У КАЖДОГО ДНЯ НЕДЕЛИ СВОЁ ОКНО, — стенд проверок дня шкалы «Пиков»
/// (DEF-254).
///
/// Зачем не <see cref="AgentCatalog.DeepSeek"/>. У него окна только будничные и одинаковые
/// (пн–пт 01:00–04:00 и 06:00–10:00 UTC): «взяли вторник вместо среды» на числах не видно,
/// а на выходных пусто и там, и там — поэтому сдвиг дня на один ловился бы только по понедельникам
/// и субботам. Здесь у каждого дня своё получасовое окно, и подмена дня видна в любой день недели.
/// </summary>
internal static class PeakDayFixture
{
    /// <summary>Профиль из семи окон: день `d` (0 = воскресенье) занят с `d` часов, на полчаса.</summary>
    public static AgentProfile DistinctDays()
    {
        var windows = new List<PeakWindow>(7);

        for (var day = 0; day < 7; day++)
        {
            var from = day * 60;

            windows.Add(new PeakWindow(new[] { day }, from, from + 30));
        }

        return AgentCatalog.DeepSeek with { PeakWindows = windows };
    }
}
