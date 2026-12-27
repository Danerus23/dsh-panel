using System.Reflection;

namespace DshPanel.Views;

/// <summary>
/// BUILD-ID ВОЛНЫ В «О ПРОГРАММЕ» (DEF-331; решение владельца 26.12.2026).
///
/// Схема: build-id = короткий коммит + имя волны (<c>8b3d077-debt-balance</c>), а версия
/// bump-ится ТОЛЬКО на выпуске. Собирает его MSBuild (<c>Directory.Build.props</c>, target
/// <c>SetWaveBuildId</c>) в <c>AssemblyInformationalVersion</c>: <c>&lt;Version&gt;+&lt;build-id&gt;</c>.
/// Здесь — ОДНА чистая функция, которая режет эту строку по «+»; тот же хвост читает телефонный
/// экран (<c>PhoneWeb.Boot</c> → ключ <c>PhoneWebAboutBuild</c>), поэтому два экрана не расходятся.
/// </summary>
public static class AboutBuild
{
    /// <summary>Хвост после «+» в <c>AssemblyInformationalVersion</c>; пусто — сборка без build-id.</summary>
    public static string FromInformational(string? informational)
    {
        var text = (informational ?? string.Empty).Trim();
        var plus = text.IndexOf('+');

        return plus >= 0 ? text[(plus + 1)..].Trim() : string.Empty;
    }

    /// <summary>Build-id этой сборки — из её же атрибута, а не из переменных сборки.</summary>
    public static string Id(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        return FromInformational(
            assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
    }
}
