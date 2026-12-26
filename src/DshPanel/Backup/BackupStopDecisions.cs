using DshPanel.Shell;
using DshPanel.Views;

namespace DshPanel.Backup;

/// <summary>
/// ДЛЯ ЧЕГО СПРАШИВАЕМ ПРО СЕРВЕР. Слова вопроса и отказ гашения разные: при копии человек
/// «снимает копию», при накате — «восстанавливает»; один и тот же текст про другое действие
/// читался бы как обращение не к тому (S11).
/// </summary>
public enum BackupPurpose
{
    /// <summary>Снять копию.</summary>
    Copy,

    /// <summary>Разложить копию обратно (восстановление).</summary>
    Restore,
}

/// <summary>
/// Решение окна копий по вопросу «сервер работает — погасить?» и по тому, чем этот вопрос кончился.
///
/// Зачем это отдельный файл, а не пять строк в окне. В окне эти строки уже были — и были НЕВЕРНЫ:
/// выбор «погасить» не гасил ничего (вызов гашения не делался вовсе), а движку при этом сообщалось,
/// что сервер не работает, — то есть копия снималась с живого процесса и в отчёте выглядела целой.
/// Дефект держался именно потому, что решение жило в обработчике нажатия, где его ни одна проверка
/// без экрана достать не могла (найдено рабочим-подагентом 26.09.2026).
///
/// Здесь — чистый разбор без окон и без сервера: его можно проверить по одному случаю на исход.
/// </summary>
public static class BackupStopDecisions
{
    /// <summary>
    /// Чем назвать отказ гашения: у копии и у наката СВОИ слова (S11). До этой правки при накате
    /// человек читал «копия не снята», хотя он восстанавливал.
    /// </summary>
    public static string StopFailedFormat(BackupPurpose purpose) =>
        purpose == BackupPurpose.Restore ? PanelStrings.RestoreStopFailedFormat : PanelStrings.BackupStopFailedFormat;

    /// <summary>
    /// СЛОВА ВОПРОСА — ОДНО МЕСТО НА ДВА ДЕЙСТВИЯ (S11). Окно берёт их отсюда, а не выбирает само:
    /// у выбора есть проверка без экрана, у окна — нет.
    /// </summary>
    public static StopWords Words(BackupPurpose purpose) =>
        purpose == BackupPurpose.Restore
            ? new StopWords(
                PanelStrings.RestoreStopTitle,
                PanelStrings.RestoreStopQuestionFormat,
                PanelStrings.BackupStopCancel,
                PanelStrings.RestoreStopNo,
                PanelStrings.RestoreStopYes,
                PanelStrings.TipRestoreStopCancelButton,
                PanelStrings.TipRestoreStopLiveButton,
                PanelStrings.TipRestoreStopStopButton)
            : new StopWords(
                PanelStrings.BackupStopTitle,
                PanelStrings.BackupStopQuestionFormat,
                PanelStrings.BackupStopCancel,
                PanelStrings.BackupStopNo,
                PanelStrings.BackupStopYes,
                PanelStrings.TipBackupStopCancelButton,
                PanelStrings.TipBackupStopLiveButton,
                PanelStrings.TipBackupStopStopButton);

    /// <summary>
    /// Чем кончилось решение человека и попытка гашения.
    /// </summary>
    /// <param name="Proceed">
    /// Делать ли работу дальше. <c>false</c> — человек отказался или сервер погасить не удалось;
    /// в обоих случаях копия НЕ снимается и накат НЕ начинается.
    /// </param>
    /// <param name="LiveCopy">
    /// Работа идёт по ЖИВОМУ серверу. Это значение уходит в движок и превращается там в честную
    /// строку отчёта «копия снята на ходу, сессии могли дописываться». Поэтому оно обязано быть
    /// правдой о сервере, а не выражением намерения человека: если гашение не удалось, сервер
    /// работает, и оговорка обязана остаться.
    /// </param>
    public readonly record struct StopOutcome(bool Proceed, bool LiveCopy);

    /// <summary>
    /// Разобрать исход вопроса.
    ///
    /// <paramref name="serverRunning"/> — работал ли сервер в тот момент, когда человек нажал кнопку.
    /// <paramref name="choice"/> — что человек выбрал (окно вопроса возвращает ровно это).
    /// <paramref name="stopSucceeded"/> — удалось ли погасить; спрашивается ТОЛЬКО при
    /// <see cref="StopChoice.StopAndContinue"/>, потому что в остальных случаях гашения не просят.
    /// </summary>
    public static StopOutcome Decide(bool serverRunning, StopChoice choice, bool stopSucceeded)
    {
        if (!serverRunning)
            return new StopOutcome(Proceed: true, LiveCopy: false);

        return choice switch
        {
            // Человек отказался: работа НЕ делается. Молчаливое «ну тогда на ходу» было бы
            // решением за него в вопросе о его данных.
            StopChoice.Cancel => new StopOutcome(Proceed: false, LiveCopy: false),

            // Копия «на ходу» выбрана осознанно, и это названо в отчёте.
            StopChoice.ContinueLive => new StopOutcome(Proceed: true, LiveCopy: true),

            // Просили погасить и погасили: только теперь оговорка снимается.
            StopChoice.StopAndContinue when stopSucceeded => new StopOutcome(Proceed: true, LiveCopy: false),

            // Просили погасить, а сервер остался жив (отказ в подтверждении, чужая ошибка, занятые
            // файлы). Работу не делаем: обещание «копия получается целой» не выполнено, а выдать
            // живую копию за цельную — это ровно та ложь, ради которой вопрос и задавался.
            _ => new StopOutcome(Proceed: false, LiveCopy: true),
        };
    }
}

/// <summary>
/// Слова вопроса гашения на одно действие: заголовок, вопрос (с портом), три подписи и три
/// подсказки. Собраны записью, а не шестью свойствами, чтобы окно не могло взять половину от
/// копии, а половину от наката.
/// </summary>
public sealed record StopWords(
    string Title,
    string QuestionFormat,
    string Cancel,
    string Live,
    string Stop,
    string TipCancel,
    string TipLive,
    string TipStop);
