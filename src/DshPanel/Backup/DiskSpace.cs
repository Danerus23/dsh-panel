using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using DshPanel.Shell;

namespace DshPanel.Backup;

/// <summary>
/// МЕСТО НА ДИСКЕ — одно место на всю панель, где решается «это не хватило места» (S09).
///
/// **От какого случая.** Полный диск на восстановлении назывался «файлы заняты»
/// (`RestoreLockedFilesFailedFormat`): человек читал неправду о причине и закрывал программы,
/// которые ни при чём. Причина у двух отказов разная, и различает их не текст исключения,
/// а код ошибки Windows: 112 (`ERROR_DISK_FULL`) и 39 (`ERROR_HANDLE_DISK_FULL`).
///
/// ⚠️ Почему не по тексту: текст исключения локализован системой и меняется от выпуска к
/// выпуску. Код — тот же самый всегда, и проверка на нём может упасть (см. мутации в отчёте).
/// </summary>
public static class DiskSpace
{
    private const int ErrorDiskFull = 112;
    private const int ErrorHandleDiskFull = 39;

    /// <summary>
    /// Не хватило места. Смотрим и на HRESULT, и на Win32-код: разные пути .NET кладут
    /// причину в разные поля, а `IOException` с кодом 112 — то, чем кончается запись файла.
    /// Вложенные исключения тоже проверяются: обёртка не должна прятать причину.
    /// </summary>
    public static bool IsFull(Exception? error)
    {
        for (var current = error; current is not null; current = current.InnerException)
        {
            if (current is Win32Exception win32 && IsFullCode(win32.NativeErrorCode)) return true;

            // HResult у IOException — это HRESULT (0x80070070), младшее слово несёт код Win32.
            if (IsFullCode(current.HResult & 0xFFFF)) return true;
        }

        return false;
    }

    private static bool IsFullCode(int code) => code is ErrorDiskFull or ErrorHandleDiskFull;

    /// <summary>
    /// Диск, на котором лежит путь, — словами для человека: «C:». Не разобралось — пусто,
    /// и тогда строка скажет «на диске» без имени, а не соврёт чужим именем.
    /// </summary>
    public static string DriveName(string? path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;

            var root = Path.GetPathRoot(Path.GetFullPath(path.Trim()));
            return string.IsNullOrWhiteSpace(root) ? string.Empty : root.TrimEnd('\\', '/');
        }
        catch
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Сколько свободно на диске пути. Не прочиталось — <c>null</c>, а не ноль:
    /// «не знаю» и «места нет» — разные ответы, и второй пугал бы человека зря.
    /// </summary>
    public static long? Free(string? path)
    {
        try
        {
            var drive = DriveName(path);
            if (drive.Length == 0) return null;

            return new DriveInfo(drive).AvailableFreeSpace;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Хватает ли места под ожидаемый объём. Запас не выдумываем: считаем по тому же числу,
    /// которое человеку показали («примерно столько займут данные»), и говорим «не хватит»
    /// только когда оно больше свободного.
    /// </summary>
    public static bool Fits(long need, long? free) => need <= 0 || free is null || need <= free.Value;

    /// <summary>Строка отказа для копии: свои слова вместо текста исключения (S09).</summary>
    public static string NoSpaceCopyText(string archivePath) => string.Format(
        CultureInfo.CurrentCulture, PanelStrings.BackupNoSpaceFormat, DriveName(archivePath));
}
