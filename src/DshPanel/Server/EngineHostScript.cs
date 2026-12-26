using System.Globalization;
using System.IO;

namespace DshPanel.Server;

/// <summary>
/// ХОСТ ВЫВОДА ДВИЖКА — маленький сценарий Node, который держит ФАЙЛ журнала и трубы движка
/// (t32, круг 13; причина «сервер падает сам без причины»).
///
/// **От какого случая.** Панель запускала движок с <c>RedirectStandardOutput/Error = true</c>,
/// и stdout/stderr ребёнка были ТРУБАМИ, привязанными к процессу панели. 29.11.2026 владелец
/// запустил новую сборку панели: прежний процесс панели завершился (сервер при этом НЕ гасится —
/// это задумано), труба умерла, на следующей записи в stdout движок получил broken pipe и вышел
/// кодом 1 — и не смог напечатать причину, потому что печатать было уже некуда. В журнале это
/// выглядело как «сервер DSH завершился сам, tail=0, последняя запись файла за 13 минут до смерти».
///
/// **Что теперь.** Между панелью и движком стоит этот хост: он — прямой ребёнок панели, движок —
/// его ребёнок. Хост сам открывает файл <c>engine-&lt;pid&gt;.log</c> (имя — по номеру ДВИЖКА,
/// который он знает сразу после запуска) и сам пишет туда строки; трубы движка принадлежат хосту,
/// а не панели. Панель умирает — хост и движок живут, файл продолжает пополняться. Хост выходит
/// ровно тогда, когда выходит движок, и отдаёт ЕГО код выхода — поэтому «код 1» по-прежнему
/// доходит до панели.
///
/// **Формат файла НЕ меняется:** <c>дата время.мс out| строка</c> (поток виден по метке; метка
/// нужна ещё и потому, что stderr/stdout идут в один файл). Метку ставит хост — те же три
/// составляющих, что ставила панель: местное время с миллисекундами, пометка потока, строка.
/// Ротация тоже прежняя: <see cref="EngineStderrLog.MaxFileBytes"/> на файл,
/// <see cref="EngineStderrLog.MaxFiles"/> файлов на запуск, дальше в файл не пишется.
///
/// **Почему Node, а не <c>cmd.exe</c>.** Node на машине есть всегда (на нём работает сам движок),
/// и он умеет ровно то, что нужно: открыть файл, перенаправить два потока и вернуть код выхода.
/// <c>cmd /c … 1&gt;&gt;файл</c> не даёт номера процесса движка (панель видела бы номер обёртки),
/// а имя <c>engine-&lt;pid&gt;.log</c> и запись «этот сервер наш» держатся именно на нём.
///
/// ⚠️ **Сценарий — наш код на диске** (<c>state\engine-host.js</c>), поэтому он версионирован:
/// сменился текст — файл перезаписывается при следующем запуске движка (<see cref="Ensure"/>).
/// Он не секрет и не данные человека; каталог — тот же <c>state\</c>, что у журналов.
/// </summary>
public static class EngineHostScript
{
    /// <summary>Имя сценария внутри каталога состояния.</summary>
    public const string FileName = "engine-host.js";

    /// <summary>Приставка файла-рукопожатия: <c>engine-host-&lt;pid хоста&gt;.txt</c>.</summary>
    public const string HandshakePrefix = "engine-host-";

    /// <summary>Строка рукопожатия с номером ДВИЖКА (его читает панель).</summary>
    public const string EnginePidPrefix = "engine-pid=";

    /// <summary>Полный путь сценария в названном каталоге состояния.</summary>
    public static string PathFor(string stateDir) => Path.Combine(stateDir, FileName);

    /// <summary>Путь файла рукопожатия для названного процесса-хоста.</summary>
    public static string HandshakePath(string stateDir, int hostPid) =>
        Path.Combine(stateDir, HandshakePrefix + hostPid.ToString(CultureInfo.InvariantCulture) + ".txt");

    /// <summary>
    /// ЗАВЕСТИ СЦЕНАРИЙ на диске. Пишется только если текста нет или он устарел (сравнение целиком):
    /// так правка сценария доезжает до машины, а лишней записи на каждом старте нет.
    /// Отказ (нет прав, занято) НЕ роняет запуск: панель ниже скажет, что хоста нет.
    /// </summary>
    public static bool Ensure(string stateDir)
    {
        if (string.IsNullOrWhiteSpace(stateDir)) return false;

        try
        {
            Directory.CreateDirectory(stateDir);

            var path = PathFor(stateDir);

            if (File.Exists(path) && string.Equals(File.ReadAllText(path), Text, StringComparison.Ordinal))
                return true;

            File.WriteAllText(path, Text);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// ДОЖДАТЬСЯ НОМЕРА ДВИЖКА от хоста. Хост пишет файл рукопожатия сразу после запуска движка;
    /// панель читает его и дальше зовёт движок ЕГО номером (имя журнала, запись «этот сервер наш»,
    /// строка завершения). 0 — хост не ответил: запуск продолжается, но движок останется безымянным,
    /// и панель обязана сказать это словами.
    /// </summary>
    public static int WaitForEnginePid(string stateDir, int hostPid, TimeSpan limit)
    {
        if (string.IsNullOrWhiteSpace(stateDir) || hostPid <= 0) return 0;

        var path = HandshakePath(stateDir, hostPid);
        var deadline = DateTime.UtcNow + limit;

        while (DateTime.UtcNow < deadline)
        {
            var pid = ReadEnginePid(path);
            if (pid > 0) return pid;

            // Хост мог умереть, так и не запустив движок: ждать дольше нечего.
            if (!ProcessFacts.IsAlive(hostPid)) return ReadEnginePid(path);

            Thread.Sleep(25);
        }

        return ReadEnginePid(path);
    }

    /// <summary>Номер движка из файла рукопожатия; 0 — файла нет, он битый или номер не положительный.</summary>
    public static int ReadEnginePid(string handshakePath)
    {
        try
        {
            if (!File.Exists(handshakePath)) return 0;

            foreach (var line in File.ReadLines(handshakePath))
            {
                var text = line.Trim();
                if (!text.StartsWith(EnginePidPrefix, StringComparison.Ordinal)) continue;

                return int.TryParse(text[EnginePidPrefix.Length..], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var pid) && pid > 0
                    ? pid
                    : 0;
            }
        }
        catch (IOException)
        {
            // Файл читают/переписывают одновременно — это не ошибка: попробуем в следующий раз.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return 0;
    }

    /// <summary>
    /// УБРАТЬ РУКОПОЖАТИЯ МЁРТВЫХ ХОСТОВ: хост НЕ удаляет свой файл на выходе НАМЕРЕННО — движок
    /// мог умереть раньше, чем панель прочитала номер (короткоживущий движок — самый частый случай
    /// падения). Файл крошечный, и его убирает СЛЕДУЮЩИЙ старт — но только у мёртвого хоста.
    /// Живых не трогаем никогда: у них рукопожатие ещё может быть нужно.
    /// </summary>
    public static int DeleteDeadHandshakes(string stateDir)
    {
        if (string.IsNullOrWhiteSpace(stateDir)) return 0;

        string[] found;

        try
        {
            found = Directory.GetFiles(stateDir, HandshakePrefix + "*.txt", SearchOption.TopDirectoryOnly);
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }

        var removed = 0;

        foreach (var path in found)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (!int.TryParse(name[HandshakePrefix.Length..], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var hostPid) || hostPid <= 0)
                continue;

            if (ProcessFacts.LivenessOf(hostPid) != ProcessFacts.Liveness.Dead) continue;

            try
            {
                File.Delete(path);
                removed++;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return removed;
    }

    /// <summary>
    /// СЦЕНАРИЙ ЦЕЛИКОМ. Одна строка — одно решение, и каждое названо: почему файл открывает хост,
    /// почему панель может умереть, почему ошибка записи не валит движок, почему код выхода — код
    /// движка, и почему <c>engine-host-&lt;pid&gt;.txt</c> ОСТАЁТСЯ после выхода (панель могла не успеть
    /// прочитать номер, а следующий старт уберёт файл мёртвого хоста).
    /// </summary>
    public const string Text = """
'use strict';
// DSH Panel 2.0 — engine output host (t32). Generated by EngineHostScript.cs; edited there only.
//
// Why: engine stdout/stderr used to be pipes owned by the panel process. When the panel exited
// (a new build was started; the engine is deliberately NOT stopped), the pipe died and the engine
// got a broken pipe on the next write and exited with code 1 — without a chance to print why.
// This host is the engine's parent instead: it owns the pipes and the log file, so the engine
// survives the panel. The host forwards the engine's exit code to the panel.
//
// File format is unchanged: 'yyyy-MM-dd HH:mm:ss.fff out| <line>' / 'err| <line>'.
// Rotation: MaxFileBytes per file, MaxFiles files per run, then no more file writes.

const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { spawn } = require('node:child_process');

const stateDir = process.argv[2];
const nodePath = process.argv[3];
const binPath = process.argv[4];
const port = process.argv[5];
const maxBytes = Number(process.argv[6]);
const maxFiles = Number(process.argv[7]);

const eol = os.EOL;

let index = 0;
let bytes = 0;
let stopped = false;
let childPid = 0;

function logFile(i) {
    return path.join(stateDir, 'engine-' + childPid + (i <= 0 ? '' : '-' + (i + 1)) + '.log');
}

function open(i) {
    index = i;
    const file = logFile(i);
    try { bytes = fs.existsSync(file) ? fs.statSync(file).size : 0; } catch (e) { bytes = 0; }
    // DEF-251: the log is NOT held open. t32 kept a write handle open here, and the backup
    // could not read a file that was open for writing: 'used by another process', whole archive lost.
    // Every line is opened, appended and closed by appendFileSync in writeLine.
}

function stamp() {
    const d = new Date();
    const p = (n, w) => String(n).padStart(w || 2, '0');
    return d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate()) + ' ' +
        p(d.getHours()) + ':' + p(d.getMinutes()) + ':' + p(d.getSeconds()) + '.' +
        p(d.getMilliseconds(), 3);
}

// The same masking the panel used to apply before writing: the entry link carries a random token,
// and this file outlives the session and goes into the backup and the report (red line 7).
function redact(text) {
    return String(text)
        .replace(/token=[^\s&"']+/gi, 'token=***')
        .replace(/"token"\s*:\s*"[^"]*"/gi, '"token":"***"')
        .trimEnd();
}

function writeLine(kind, rawText) {
    if (stopped) return;
    const text = redact(rawText);
    if (text.length === 0) return;
    try {
        const line = stamp() + ' ' + kind + '| ' + text + eol;
        const size = Buffer.byteLength(line, 'utf8');
        if (bytes + size > maxBytes) {
            if (index + 1 >= maxFiles) { stopped = true; return; }
            open(index + 1);
            writeLine(kind, rawText);
            return;
        }
        // One line — one open/append/close: between lines the file is free, so the archive reads it.
        fs.appendFileSync(logFile(index), line);
        bytes += size;
    } catch (e) { /* the log never brings the engine down */ }
}

function forward(text) {
    // The panel reads this while it is alive. A dead panel means a broken pipe: it is NOT our
    // problem, and it must never kill the engine (that was the original defect).
    try { process.stdout.write(text + eol); } catch (e) { }
}

process.stdout.on('error', () => { });
process.on('uncaughtException', () => { });

let child = null;

try {
    child = spawn(nodePath, [binPath, 'web', '--no-open', '--port', port], {
        env: process.env,
        windowsHide: true,
        stdio: ['ignore', 'pipe', 'pipe'],
    });
} catch (e) {
    process.exit(2);
}

childPid = child.pid || 0;

if (childPid <= 0) {
    child.on('error', () => { process.exit(2); });
    child.on('exit', (code) => { process.exit(typeof code === 'number' ? code : 2); });
} else {
    const handshake = path.join(stateDir, 'engine-host-' + process.pid + '.txt');
    // КАТАЛОГ УЖЕ ЕСТЬ (его создал тот, кто запустил хоста); mkdirSync на существующем каталоге
    // бросает EEXIST — и раньше это съедало ЗАПИСЬ РУКОПОЖАТИЯ в том же try. Две отдельные попытки.
    try { if (!fs.existsSync(stateDir)) fs.mkdirSync(stateDir); } catch (e) { }
    try { fs.writeFileSync(handshake, 'engine-pid=' + childPid + eol); } catch (e) { }

    open(0);

    const feeder = (kind) => {
        let buffer = '';
        return (chunk) => {
            buffer += chunk.toString('utf8');
            let cut;
            while ((cut = buffer.indexOf('\n')) >= 0) {
                const line = buffer.slice(0, cut).replace(/\r$/, '');
                buffer = buffer.slice(cut + 1);
                writeLine(kind, line);
                forward(line);
            }
        };
    };

    child.stdout.on('data', feeder('out'));
    child.stderr.on('data', feeder('err'));

    child.on('error', () => {
        // Рукопожатие НЕ удаляем: движок мог умереть раньше, чем панель его прочитала — файл
        // останется уликой, а мёртвые уберёт DeleteDeadHandshakes при следующем старте.
        process.exit(2);
    });

    child.on('close', (code) => {
        // Рукопожатие НЕ удаляется на выходе (см. выше): панель могла ещё не успеть его прочитать.
        process.exit(typeof code === 'number' ? code : 1);
    });
}
""";
}
