using DshPanel.Shell;

namespace DshPanel.Balance;

/// <summary>
/// ШЕСТЬ СОСТОЯНИЙ БАЛАНСА (и ещё три, которые жизнь подкидывает сверх заказа), одним значением.
///
/// **Откуда список.** Владелец 19.11.2026 (`design-itog3.md` §2 п. 7) назвал шесть: есть /
/// не запрашивался / нет ключа / ключ не принят / исчерпан / ниже порога. Их и требует C2-b,
/// и каждое обязано отличаться СЛОВАМИ, а не только цветом: «не спрашивали» и «ключ не принят» —
/// разные положения дел, и человеку от них нужно разное.
///
/// ⚠️ **Три сверх заказа — не выдумка, а честность.** Панель умеет не только эти шесть:
/// прогон без права читать ключ (<c>Locked</c>), неудачный запрос (<c>Failed</c>) и запрет
/// запрашивать вовсе (нет права) — реальные состояния, и «притвориться одним из шести»
/// значило бы соврать. Поэтому они названы отдельно, а не слиты с соседними.
/// </summary>
public enum BalanceFace
{
    /// <summary>Баланс не читается: прогон проверки или изоляции (права на ключ нет).</summary>
    Locked,

    /// <summary>Ещё не спрашивали (панель только открылась либо запрос ещё не делался).</summary>
    NotRequested,

    /// <summary>Файла ключа модели нет — спрашивать нечего.</summary>
    NoKey,

    /// <summary>Аккаунт не вошёл, а ключ не найден: причина — «войдите в аккаунт» (t16).</summary>
    AccountSignedOut,

    /// <summary>Ключ не найден, а аккаунт не дал баланса: причина — «ключ не найден» (t16).</summary>
    KeyNotFound,

    /// <summary>Сервер DSH отверг ключ модели (401/403) — это НЕ «счёт исчерпан».</summary>
    KeyRejected,

    /// <summary>Счёт исчерпан: сервер ответил «недоступен», суммы может не быть вовсе.</summary>
    Exhausted,

    /// <summary>Сумма есть, но она ниже порога предупреждения из настроек.</summary>
    BelowThreshold,

    /// <summary>Сумма есть и порог не нарушен.</summary>
    Loaded,

    /// <summary>Запрос не удался (сеть, отказ сервера) — не «нет ключа» и не «не спрашивали».</summary>
    Failed,
}

/// <summary>
/// ЧТО ОКНО ГОВОРИТ ПРО БАЛАНС — ЧИСТЫЕ РЕШЕНИЯ, без единой ссылки на Avalonia.
///
/// Зачем отдельно от окна: шесть состояний перебираются проверками без экрана, а окно
/// остаётся тонким — подставить слова, тон и шарик. Тот же приём, что у
/// <see cref="Server.ServerPanelModel"/>: решения проверяются без экрана, а не глазами.
///
/// **Никаких символов валют и конвертации** (`design-itog3.md` §3): сумма показывается ровно
/// такой, какой её отдал сервер (<see cref="BalanceResult.Summary"/> — «12.34 CNY»),
/// и код валюты берётся из <see cref="BalanceResult.Currency"/>, а не подбирается.
/// </summary>
public static class BalanceRows
{
    /// <summary>
    /// СОСТОЯНИЕ БАЛАНСА. Порядок разбора важен и назван: сначала «читать нечего» (прогон),
    /// потом отказ ключа (он НЕ «не спрашивали»), потом «ещё не спрашивали», и только затем сумма.
    /// </summary>
    public static BalanceFace Face(bool allowed, BalanceResult result, bool warnEnabled, decimal threshold)
    {
        if (!allowed) return BalanceFace.Locked;

        if (!result.Ok)
        {
            if (result.Rejected) return BalanceFace.KeyRejected;
            if (result.KeyMissing)
                return result.AccountSignedOut ? BalanceFace.AccountSignedOut : BalanceFace.KeyNotFound;
            if (result.AccountSignedOut) return BalanceFace.AccountSignedOut;

            return result.Error.Length > 0 ? BalanceFace.Failed : BalanceFace.NotRequested;
        }

        if (!result.Available) return BalanceFace.Exhausted;

        return warnEnabled && BalanceDecisions.IsBelow(result.Total, threshold)
            ? BalanceFace.BelowThreshold
            : BalanceFace.Loaded;
    }

    /// <summary>Крупная строка баланса — словами, по состоянию.</summary>
    public static string Big(BalanceFace face, BalanceResult result) => face switch
    {
        // СУММА — КАК ОТДАЛ СЕРВЕР (Summary уже с кодом валюты: «12.34 CNY», «12.34 CNY + 5.00 USD»).
        BalanceFace.Loaded or BalanceFace.BelowThreshold => result.Summary,

        BalanceFace.NotRequested => PanelStrings.BalanceNotRequested,
        BalanceFace.NoKey => PanelStrings.DetailsKeyMissing,
        BalanceFace.AccountSignedOut => PanelStrings.BalanceAccountSignedOut,
        BalanceFace.KeyNotFound => PanelStrings.BalanceKeyNotFound,

        // КОРОТКОЕ «Счёт недоступен» — слово владельца для отвергнутого ключа (R4): длинная
        // инструкция живёт в подсказке и в подробностях, а строка остаётся читаемой.
        BalanceFace.KeyRejected => PanelStrings.BalanceUnavailableShort,

        BalanceFace.Exhausted => PanelStrings.BalanceUnavailable,
        BalanceFace.Failed => PanelStrings.BalanceFailed,
        _ => PanelStrings.BalanceLocked,
    };

    /// <summary>Подпись под крупной строкой: пояснение ЭТОГО состояния, а не повтор крупной строки.</summary>
    public static string Note(BalanceFace face, string detailText) => face switch
    {
        BalanceFace.KeyRejected => PanelStrings.DetailsKeyRejected,

        // У остальных состояние уже названо крупной строкой, а пояснение даёт контроллер
        // (состав валют, отметка «обновлено HH:mm», причина отказа словами).
        _ => detailText,
    };

    /// <summary>
    /// ТОН состояния. «Не спрашивали» и «нет ключа» — внимание, а не авария: панель не сломана,
    /// она ещё не знает числа. Красный — только там, где счёт действительно недоступен.
    /// </summary>
    public static TrayTone Tone(BalanceFace face) => face switch
    {
        BalanceFace.Loaded => TrayTone.Good,
        BalanceFace.KeyRejected or BalanceFace.Exhausted => TrayTone.Bad,
        BalanceFace.Locked => TrayTone.Neutral,
        _ => TrayTone.Warning,
    };

    /// <summary>
    /// НУЖЕН ЛИ ШАРИК У СТРОКИ. Правило владельца (R5): у КАЖДОГО неисправного состояния есть
    /// шарик рядом со словом. У здорового баланса шарика нет — он там ничего не сообщает.
    /// </summary>
    public static bool ShowsDot(BalanceFace face) => face != BalanceFace.Loaded;

    /// <summary>
    /// ЖЁЛТАЯ ПОМЕТКА «ниже порога» — только у своего состояния: она объясняет, ЧЕМ плоха сумма,
    /// а не повторяет «внимание». Формат берётся из словаря вместе с кодом валюты сервера.
    /// </summary>
    public static string? ThresholdMark(BalanceFace face, decimal threshold, string currency) =>
        face == BalanceFace.BelowThreshold
            ? string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                PanelStrings.BalanceBelowThresholdFormat,
                threshold.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture),
                currency)
            : null;

    /// <summary>
    /// ПОДРОБНОСТЬ БЕЗ ПОВТОРА ОТМЕТКИ «обновлено HH:mm» (t25, DEF-347): контроллер уже
    /// вписывает дату в Detail (t16), а плитка показывает её отдельной тихой строкой; две даты —
    /// лишняя строка и шум. Срезаем только точный хвост « · {checked}» или равную строку.
    /// </summary>
    public static string DetailWithoutChecked(string detailText, string checkedText)
    {
        if (detailText.Length == 0 || checkedText.Length == 0) return detailText;
        if (string.Equals(detailText, checkedText, StringComparison.Ordinal)) return string.Empty;

        var suffix = " · " + checkedText;
        return detailText.EndsWith(suffix, StringComparison.Ordinal)
            ? detailText[..^suffix.Length]
            : detailText;
    }


    /// <summary>Строка «Порог» в подробностях: число и код валюты как отдал сервер.</summary>
    public static string ThresholdText(decimal threshold, string currency)
    {
        var number = threshold.ToString("0.00", System.Globalization.CultureInfo.CurrentCulture);

        return currency.Length > 0 ? number + " " + currency : number;
    }
}
