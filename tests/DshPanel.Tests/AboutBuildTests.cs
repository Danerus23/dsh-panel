using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using DshPanel.Localization;
using DshPanel.Server;
using DshPanel.Shell;
using DshPanel.Views;
using Xunit;

namespace DshPanel.Tests;

/// <summary>
/// BUILD-ID ВОЛНЫ (DEF-331; решение владельца 26.12.2026): build-id = короткий коммит + имя волны
/// (<c>&lt;sha7&gt;-phone-hygiene</c>), версия bump-ится только на выпуске. Собирает его MSBuild
/// (<c>Directory.Build.props</c>), читают — телефонный «О приложении» (<c>PhoneWeb.Boot</c> → ключ
/// <c>PhoneWebAboutBuild</c>) и раздел «О программе» настроек; здесь проверяется ГОТОВАЯ сборка,
/// а не переменные MSBuild, поэтому «обнулить build-id» ловится сборкой и тестом.
/// </summary>
[Collection(PanelLookCollection.Name)]
public class AboutBuildTests
{
    private static string BuildId() => AboutBuild.Id(typeof(AboutInfo).Assembly);

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);

        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DshPanel.slnx")))
            dir = dir.Parent;

        Assert.NotNull(dir);
        return dir!.FullName;
    }

    private static string GitShortHead()
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = RepoRoot(),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        info.ArgumentList.Add("rev-parse");
        info.ArgumentList.Add("--short=7");
        info.ArgumentList.Add("HEAD");

        using var process = Process.Start(info);
        Assert.NotNull(process);

        var output = process!.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();

        Assert.True(process.WaitForExit(15000), "git rev-parse не завершился");
        Assert.True(process.ExitCode == 0, "git rev-parse упал: " + error);

        return output.Trim();
    }

    /// <summary>
    /// СБОРКА ОТЛИЧИМА: build-id непуст, содержит короткий коммит и имя волны, а версия — 2.6.2.
    /// Мутация «обнулить build-id» (Directory.Build.props) роняет первое утверждение; мутация
    /// «убрать волну» — второе; «поднять версию» — последнее.
    /// </summary>
    [Fact]
    public void Сборка_отличима_build_id_непуст_содержит_коммит_и_волну()
    {
        var commit = GitShortHead();
        var build = BuildId();

        Assert.False(string.IsNullOrWhiteSpace(build), "build-id обязан быть непустым");
        Assert.Contains(commit, build, StringComparison.Ordinal);
        Assert.Contains("phone-hygiene", build, StringComparison.Ordinal);
        Assert.Equal(commit + "-phone-hygiene", build);

        // ВЕРСИЯ НЕ ДВИГАЕТСЯ ВОЛНОЙ: только выпуск её bump-ит.
        Assert.Equal("2.6.2", AboutInfo.PanelVersion);
        var assembly = typeof(AboutInfo).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? string.Empty;

        Assert.Equal("2.6.2", informational.Split('+')[0]);
        Assert.Equal(new Version(2, 6, 2, 0), assembly.GetName().Version);
    }

    /// <summary>
    /// BUILD-ID В ТЕЛЕФОННОМ «О ПРИЛОЖЕНИИ» ×3: один и тот же build-id приходит в boot на всех трёх
    /// языках, а слово «Сборка» на месте (PhoneWebAboutBuild) — ru/en/zh.
    /// </summary>
    [Fact]
    public void Сборка_показана_в_телефонном_о_приложении_на_трёх_языках()
    {
        var build = BuildId();

        var labels = new Dictionary<string, string>
        {
            ["ru"] = "Сборка",
            ["en"] = "Build",
            ["zh"] = "构建",
        };

        foreach (var pair in labels)
        {
            Assert.Equal(pair.Value, Loc.TIn(pair.Key, "PhoneWebAboutBuild"));

            using var boot = JsonDocument.Parse(PhoneWeb.Boot(pair.Key, false, string.Empty));

            Assert.Equal("2.6.2", boot.RootElement.GetProperty("version").GetString());
            Assert.Equal(build, boot.RootElement.GetProperty("build").GetString());
        }
    }

    /// <summary>Строка сборки видна в разделе «О программе» настроек и содержит build-id.</summary>
    [AvaloniaFact]
    public void Строка_сборки_в_окне_настроек_показывает_build_id()
    {
        var dir = PanelTestStand.TempDir();

        try
        {
            var window = PanelTestStand.SettingsStand(dir);
            window.Show();
            PanelTestStand.Settle();

            window.ShowSection(SettingsWindow.AboutSection);
            PanelTestStand.Settle();

            var build = BuildId();
            var line = window.AboutBuildLine;

            Assert.Contains(build, line, StringComparison.Ordinal);
            Assert.Contains(Loc.T("PhoneWebAboutBuild"), line, StringComparison.Ordinal);

            window.CloseQuietly();
        }
        finally
        {
            PanelTestStand.RemoveTemp(dir);
        }
    }

    /// <summary>Хвост после «+» — одна чистая функция; без «+»/пусто — пустая строка, а не выдумка.</summary>
    [Fact]
    public void Build_идёт_из_хвоста_сведений_сборки()
    {
        Assert.Equal("abc1234-debt-balance", AboutBuild.FromInformational("2.6.0+abc1234-debt-balance"));
        Assert.Equal("x", AboutBuild.FromInformational(" 2.6.0+x "));
        Assert.Equal(string.Empty, AboutBuild.FromInformational("2.6.0"));
        Assert.Equal(string.Empty, AboutBuild.FromInformational("2.6.0+"));
        Assert.Equal(string.Empty, AboutBuild.FromInformational(null));
        Assert.Equal(string.Empty, AboutBuild.FromInformational(string.Empty));
    }
}
