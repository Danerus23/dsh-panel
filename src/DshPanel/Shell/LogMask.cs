using System.Text.RegularExpressions;

namespace DshPanel.Shell;

/// <summary>
/// МАСКА „ДЛЯ ПИСЬМА" — ОДНА НА ЖУРНАЛ И НА ОТЧЁТ (t8, разбор — <c>_team\redesign\LOGGING-AUDIT.md</c> §2, §7.3).
///
/// **От какого случая.** Маскировка жила в ДВУХ местах и оба были неполными: в журнал на диск пути
/// попадали только там, где вызывающий САМ вспомнил про <see cref="DisplayMask"/> (а два места писали
/// <c>ex.Message</c> как есть), секреты знал только отчёт (<c>IssueReport.Clean</c>), а сумма баланса
/// не маскировалась нигде — и уезжала в отчёт «Сообщить о проблеме» строкой журнала (DEF-241).
///
/// **Что здесь есть, и почему именно это.**
/// * пути профиля ВНУТРИ строки → <c>~</c> (как <see cref="DisplayMask.PathsIn"/> — путь остаётся
///   понятным, имени пользователя в нём нет);
/// * <c>token=…</c>, <c>secret=…</c>, <c>password=…</c> любой длины и <c>key=…</c> длиной от
///   <see cref="SecretValueLength"/> — так маскируется и ссылка входа движка, и ключ модели
///   в тексте ошибки, но <c>key=found</c> (наш собственный признак) остаётся читаемым;
/// * <c>sk-…</c> и <c>gh[pousr]_…</c> — узнаваемые начала ключей;
/// * заголовки <c>Cookie</c>, <c>Set-Cookie</c>, <c>Authorization</c>, <c>X-Api-Key</c> — значение
///   целиком (ими работает и движок, и калитка телефона);
/// * адрес почты → <c>***@***</c>: в выводе движка бывает учётная запись, а шаблона на неё не было
///   нигде (аудит §2, строка «e-mail — шаблона нет»).
///
/// **Чего здесь НЕТ и почему.** Сумма баланса не маскируется — она в журнал просто не пишется
/// (<c>BalanceController</c> и <c>bal.*</c> без поля суммы). Вырезать деньги шаблоном значило бы
/// гадать по формату, а «не писать вовсе» — свойство, которое нельзя забыть.
///
/// ⚠️ **Маска применяется НА ЗАПИСИ** (<see cref="PanelLog"/>), а не при сборке отчёта: тогда файл
/// на диске уже без личных данных, и отчёт физически не может утечь. Отчёт зовёт эту же дверь
/// (<c>IssueReport.Clean</c>), второй реализации нет.
///
/// **Мутации, которые обязаны падать:** «убрать маску путей» · «вернуть запись <c>ex.Message</c>
/// без маски» · «не маскировать e-mail» · «маскировать <c>key=found</c>» (проверка читаемости).
/// </summary>
public static class LogMask
{
    /// <summary>С какой длины значение после <c>key=</c> считается ключом, а не признаком.</summary>
    public const int SecretValueLength = 16;

    /// <summary>Каталог любого пользователя этой машины: <c>C:\Users\имя\…</c> → <c>~…</c>.</summary>
    private static readonly Regex ForeignProfile = new(
        @"[A-Za-z]:[\\/]+Users[\\/]+[^\\/\s""']+[\\/]?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Имя секрета, у которого значение маскируется ВСЕГДА: <c>token=…</c>, <c>secret=…</c>.</summary>
    private static readonly Regex SecretPair = new(
        @"((?:token|secret|password|apikey|api[_-]?key)\s*[=:]\s*)([^\s,;""']+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Ключ модели: маскируется только длинное значение — <c>key=found</c> остаётся читаемым.</summary>
    private static readonly Regex LongKeyPair = new(
        @"(\bkey\s*[=:]\s*)([^\s,;""']{16,})",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Узнаваемые начала ключей: <c>sk-…</c>, <c>ghp_…</c>, <c>gho_…</c> и родня.</summary>
    private static readonly Regex KeyPrefixes = new(
        @"\b(sk-[A-Za-z0-9_\-]{8,}|gh[pousr]_[A-Za-z0-9]{8,})\b",
        RegexOptions.Compiled);

    /// <summary>Заголовок целиком: имя и значение до конца строки.</summary>
    private static readonly Regex SecretHeader = new(
        @"\b(Cookie|Set-Cookie|Authorization|Proxy-Authorization|X-Api-Key)\b\s*:\s*[^\r\n]+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Схема <c>Bearer</c> — значение за ней.</summary>
    private static readonly Regex Bearer = new(
        @"\bBearer\s+[A-Za-z0-9._\-]{8,}",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Адрес почты — в чужом выводе бывает учётная запись.</summary>
    private static readonly Regex Mail = new(
        @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)+",
        RegexOptions.Compiled);

    /// <summary>
    /// ЗАМАСКИРОВАТЬ СТРОКУ ЦЕЛИКОМ и свести её в ОДНУ: переводы строк становятся разделителем,
    /// потому что правило журнала — «одна строка — одно событие» (§7.1 аудита).
    /// </summary>
    public static string Line(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        var value = text.Replace("\r\n", " · ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ');

        return Mask(PathIn(value));
    }

    /// <summary>Только замена секретов — для мест, где пути уже заменены вызывающим.</summary>
    public static string Mask(string? text)
    {
        var value = text ?? string.Empty;
        if (value.Length == 0) return value;

        value = SecretPair.Replace(value, "$1***");
        value = LongKeyPair.Replace(value, "$1***");
        value = KeyPrefixes.Replace(value, "***");
        value = SecretHeader.Replace(value, m => m.Groups[1].Value + ": ***");
        value = Bearer.Replace(value, "Bearer ***");
        value = Mail.Replace(value, "***@***");

        return value;
    }

    /// <summary>Каталог пользователя внутри строки → <c>~</c>. Путь остаётся понятным.</summary>
    public static string PathIn(string? text)
    {
        var value = text ?? string.Empty;
        if (value.Length == 0) return value;

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (!string.IsNullOrWhiteSpace(profile))
        {
            var trimmed = System.IO.Path.TrimEndingDirectorySeparator(profile);
            value = value.Replace(trimmed, "~", StringComparison.OrdinalIgnoreCase);
        }

        return ForeignProfile.Replace(value, "~");
    }

    /// <summary>
    /// ЧТО В СТРОКЕ ЕСТЬ СЕКРЕТ — для проверок и для решений «можно ли показывать»:
    /// пусто — строка чистая.
    /// </summary>
    public static bool HasSecret(string? text, out string what)
    {
        var value = text ?? string.Empty;
        what = string.Empty;

        if (value.Length == 0) return false;
        if (KeyPrefixes.IsMatch(value) || SecretHeader.IsMatch(value)
            || Bearer.IsMatch(value) || SecretPair.IsMatch(value) || LongKeyPair.IsMatch(value))
        {
            what = "secret";
            return true;
        }

        if (Mail.IsMatch(value))
        {
            what = "mail";
            return true;
        }

        return false;
    }
}
