using System.Diagnostics;
using DshPanel.Localization;

namespace DshPanel.Server;

/// <summary>
/// ДВЕРЬ «ОТКРЫТЬ ЖУРНАЛ» (BAD-DAY A, F3): показывает человеку файл вывода сервера DSH.
///
/// Открывает только СУЩЕСТВУЮЩИЙ файл и только по щелчку человека (панель сама ничего не
/// запускает). Отказ называется строкой, а не молчанием.
/// </summary>
public static class EngineJournalDoor
{
    /// <summary>Открыть файл в проводнике (с выделением) и вернуть причину отказа — пусто, если открыл.</summary>
    public static string Open(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                Loc.T("SrvEngineLogUnwrittenFormat"),
                Path.GetFileNameWithoutExtension(path ?? string.Empty));

        try
        {
            // /select открывает папку и выделяет файл — человек сразу видит, что приложить к отчёту.
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"")
            {
                UseShellExecute = true,
            });

            return string.Empty;
        }
        catch (Exception error)
        {
            // Проводник мог не запуститься (политика, нет explorer): причина — словами.
            return error.GetType().Name + ": " + error.Message;
        }
    }
}
