using DshPanel.Isolation;
using DshPanel.Server;

namespace DshPanel.Restore;

/// <summary>Чем кончилась живая проверка после наката (S15).</summary>
/// <param name="Attempted">
/// Проба ВЫПОЛНЯЛАСЬ. <c>false</c> — проверить было нечем (сервер DSH не найден, проба не смогла
/// начаться): это НЕ «не ответил», и путать их нельзя — исход наката у них разный.
/// </param>
/// <param name="Answered">Сервер поднялся и ответил на порту <see cref="Port"/>.</param>
/// <param name="Port">Порт, на котором отвечал сервер (0 — не отвечал).</param>
/// <param name="Detail">Что сказал запуск: причина отказа или хвост сервера DSH — для журнала.</param>
public sealed record RestoreLiveResult(bool Attempted, bool Answered, int Port, string Detail)
{
    /// <summary>Проба не выполнялась — это отдельный ответ, а не «не прошла».</summary>
    public static RestoreLiveResult NotAttempted(string detail) => new(false, false, 0, detail);
}

/// <summary>
/// ЖИВОЙ ПОДЪЁМ ПОСЛЕ НАКАТА — в ПРОДУКТЕ, а не только в самотесте (S15, §5 п. 5).
///
/// **От какого случая.** 17.11 панель сказала «всё ок», хотя работать было нечем: накат
/// объявлялся успешным, как только файлы легли. Живая проба существовала, но только в
/// <see cref="Backup.BackupSelfTest"/> — то есть проверяла себя, а не человека.
///
/// **Что здесь.** На ВОССТАНОВЛЕННОМ профиле поднимается настоящий сервер DSH (тот движок,
/// что нашёлся) на СВОБОДНОМ порту, и ответ считается ответом. Порт не отбирается у человека
/// и у соседних прогонов; порт владельца не занимается никогда.
///
/// ⚠️ Почему не через окно и не через «свой» сервер панели: окно к этому моменту уже закрыто
/// или вот-вот закроется, а встроить пробу в рабочий сервер значило бы гасить то, что человек
/// только что восстановил. Проба — отдельный процесс, который живёт секунды и гасится сама.
/// </summary>
public static class RestoreLive
{
    /// <summary>
    /// Сколько ждать ответа. С запасом: первый запуск в свежем домашнем каталоге достраивает
    /// профиль около минуты (замер самотеста копий).
    /// </summary>
    public static TimeSpan DefaultTimeout => TimeSpan.FromSeconds(90);

    /// <summary>
    /// Поднять сервер DSH на восстановленном профиле и дождаться ответа. Ничего не пишет в данные
    /// человека, кроме того, что пишет сам сервер DSH при первом запуске (профиль).
    /// </summary>
    public static RestoreLiveResult Check(
        AppPaths paths,
        string workingDirectory,
        DshEngine? engine,
        TimeSpan? timeout = null,
        Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(paths);

        // Поднимать нечего — это «не проверяли», а не «не ответил».
        if (engine is null) return RestoreLiveResult.NotAttempted("сервер DSH не найден");

        ServerController? controller = null;

        try
        {
            controller = new ServerController(
                paths.DshHome,
                () => workingDirectory,
                line => log?.Invoke(line),
                mayOccupyOwnerPort: false,
                locateEngine: () => engine,
                requestedPort: () => FreePort.Find(),
                allowParallelStart: true,
                files: ServerStateFiles.Under(paths, _ => { }),
                ownEngineDir: () => paths.EngineDir);

            var started = controller.Start(timeout ?? DefaultTimeout);

            if (!started.IsRunning)
            {
                // Хвост сервера — единственная улика, почему не поднялся; он же уходит в Detail.
                var tail = string.Join(
                    " / ", controller.EngineTail().TakeLast(3).Where(line => line.Length > 0));

                return new RestoreLiveResult(
                    true, false, started.Port,
                    tail.Length == 0 ? started.Detail : started.Detail + " · " + tail);
            }

            var port = started.Port;

            // Ответ получен — гасим свой проверочный сервер: человеку он не нужен.
            controller.Stop(confirmed: false);

            return new RestoreLiveResult(true, true, port, started.Detail);
        }
        catch (Exception error)
        {
            // Проба не смогла начаться: это «не проверяли», а не «сервер не отвечает».
            return RestoreLiveResult.NotAttempted($"{error.GetType().Name}: {error.Message}");
        }
        finally
        {
            try { controller?.Stop(confirmed: false); } catch { /* проба уже погашена */ }
            controller?.Dispose();
        }
    }
}
