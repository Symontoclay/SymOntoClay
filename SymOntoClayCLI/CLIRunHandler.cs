using Spectre.Console;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;

namespace SymOntoClay.CLI
{
    public class CLIRunHandler : IDisposable
    {
#if DEBUG
        private static readonly NLog.ILogger _globalLogger = NLog.LogManager.GetCurrentClassLogger();
#endif

        public CLIRunHandler()
        {
        }

        public void Run(CLICommand command)
        {
            var logs = new ConcurrentQueue<string>();

            var state = new AppState(delayMs: 500, isPaused: 0, commandMode: 0);

            var fileLogs = new ConcurrentQueue<string>();
            const string logFilePath = "console-activity.log";
            using var logSignal = new AutoResetEvent(false);

            var inputBuffer = new StringBuilder();
            using var cts = new CancellationTokenSource();

            void PushLog(string message)
            {
                var plainTimestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
                var plainText = Markup.Remove(message);

                logs.Enqueue($"[grey]{DateTime.Now:HH:mm:ss.fff}[/] {message}");
                while (logs.Count > 14)
                {
                    logs.TryDequeue(out _);
                }

                fileLogs.Enqueue($"{plainTimestamp} {plainText}");
                logSignal.Set();
            }

            PushLog("[cyan]Started. Press ':' to enter a command or 'p' to pause.[/]");

            var logWriterThread = new Thread(() => RunLogWriter(fileLogs, logFilePath, logSignal, cts.Token))
            {
                IsBackground = true,
                Name = "FileLogWriter"
            };
            logWriterThread.Start();

            //implement startup logic here

            try
            {
                AnsiConsole.Live(BuildLayout(logs.ToArray(), state, ""))
                    .AutoClear(false)
                    .Start(ctx =>
                    {
                        while (!cts.Token.IsCancellationRequested)
                        {
                            if (!Console.IsInputRedirected)
                            {
                                while (Console.KeyAvailable)
                                {
                                    var key = Console.ReadKey(intercept: true);
                                    HandleKey(key, state, inputBuffer, logs, PushLog, cts);
                                }
                            }

                            ctx.UpdateTarget(BuildLayout(logs.ToArray(), state, inputBuffer.ToString()));
                            Thread.Sleep(50);
                        }
                    });
            }
            finally
            {
                cts.Cancel();
                logSignal.Set();
                //workerThread.Join(TimeSpan.FromSeconds(2));
                logWriterThread.Join(TimeSpan.FromSeconds(2));
            }

            //throw new NotImplementedException("C0C7BB04-AD35-4CAC-A449-F9EB5D880175");
        }

        private static void HandleKey(
            ConsoleKeyInfo key,
            AppState state,
            StringBuilder inputBuffer,
            ConcurrentQueue<string> logs,
            Action<string> pushLog,
            CancellationTokenSource cts)
        {
            bool isCommandMode = Volatile.Read(ref state.CommandMode) == 1;

            if (!isCommandMode)
            {
                // Hotkey mode
                if (key.Key == ConsoleKey.Oem1 || key.Key == ConsoleKey.Oem2 || key.KeyChar is ':' or '/')
                {
                    inputBuffer.Clear();
                    Volatile.Write(ref state.CommandMode, 1);
                    return;
                }

                switch (char.ToLowerInvariant(key.KeyChar))
                {
                    case 'p':
                        TogglePause(state, pushLog);
                        break;
                    case 'c':
                        logs.Clear();
                        pushLog("[grey]Logs cleared[/]");
                        break;
                    case 'q':
                        pushLog("[yellow]Shutting down...[/]");
                        cts.Cancel();
                        break;
                }

                return;
            }

            // Command input mode
            switch (key.Key)
            {
                case ConsoleKey.Escape:
                    inputBuffer.Clear();
                    Volatile.Write(ref state.CommandMode, 0);
                    break;

                case ConsoleKey.Enter:
                    var rawCommand = inputBuffer.ToString().Trim();
                    inputBuffer.Clear();
                    Volatile.Write(ref state.CommandMode, 0);
                    ExecuteCommand(rawCommand, state, logs, pushLog, cts);
                    break;

                case ConsoleKey.Backspace:
                    if (inputBuffer.Length > 0)
                    {
                        inputBuffer.Length--;
                    }
                    break;

                default:
                    if (!char.IsControl(key.KeyChar))
                    {
                        inputBuffer.Append(key.KeyChar);
                    }
                    break;
            }
        }

        private static void TogglePause(AppState state, Action<string> pushLog)
        {
            int next = Volatile.Read(ref state.IsPaused) == 1 ? 0 : 1;
            Volatile.Write(ref state.IsPaused, next);
            pushLog(next == 1 ? "[yellow]Paused[/]" : "[green]Resumed[/]");
        }

        private static void ExecuteCommand(
            string command,
            AppState state,
            ConcurrentQueue<string> logs,
            Action<string> pushLog,
            CancellationTokenSource cts)
        {
            if (string.IsNullOrWhiteSpace(command))
                return;

            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var verb = parts[0].ToLowerInvariant();

            switch (verb)
            {
                case "pause":
                    Volatile.Write(ref state.IsPaused, 1);
                    pushLog("[yellow]Paused[/]");
                    break;

                case "resume":
                    Volatile.Write(ref state.IsPaused, 0);
                    pushLog("[green]Resumed[/]");
                    break;

                case "rate" when parts.Length == 2 && int.TryParse(parts[1], out int ms) && ms >= 50:
                    Volatile.Write(ref state.DelayMs, ms);
                    pushLog($"[green]New interval:[/] {ms} ms");
                    break;

                case "clear":
                    logs.Clear();
                    pushLog("[grey]Logs cleared[/]");
                    break;

                case "quit" or "exit":
                    pushLog("[yellow]Stopping by command...[/]");
                    cts.Cancel();
                    break;

                default:
                    pushLog($"[red]Unknown command:[/] {Markup.Escape(command)}");
                    break;
            }
        }

        private static Layout BuildLayout(string[] recentLogs, AppState state, string currentInput)
        {
            bool paused = Volatile.Read(ref state.IsPaused) == 1;
            bool cmdMode = Volatile.Read(ref state.CommandMode) == 1;
            int delay = Volatile.Read(ref state.DelayMs);

            var statusLine = paused
                ? $"[yellow]STATUS: PAUSED[/] | Interval: {delay} ms"
                : $"[green]STATUS: RUNNING[/] | Interval: {delay} ms";

            var logBody = recentLogs.Length > 0
                ? string.Join("\n", recentLogs)
                : "[grey]No entries[/]";

            var logPanel = new Panel($"{statusLine}\n\n{logBody}")
                .Header(" Execution Stream ")
                .Expand();

            var inputText = cmdMode
                ? $"[yellow]:[/]{Markup.Escape(currentInput)}[invert] [/]  [grey](Enter — execute, Esc — cancel)[/]"
                : "[grey]Hotkeys:[/] [b]p[/] pause · [b]c[/] clear · [b]:[/] command · [b]q[/] quit";

            var inputPanel = new Panel(inputText)
                .Header(cmdMode ? " Command Input " : " Controls ");

            var layout = new Layout("root")
                .SplitRows(
                    new Layout("logs").Ratio(5),
                    new Layout("input").Size(3));

            layout["logs"].Update(logPanel);
            layout["input"].Update(inputPanel);

            return layout;
        }

        private static void RunLogWriter(
            ConcurrentQueue<string> fileLogs,
            string filePath,
            EventWaitHandle signal,
            CancellationToken token)
        {
            using var writer = new StreamWriter(filePath, append: true, Encoding.UTF8)
            {
                AutoFlush = true
            };

            WaitHandle[] handles = [signal, token.WaitHandle];

            while (true)
            {
                while (fileLogs.TryDequeue(out var line))
                {
                    writer.WriteLine(line);
                }

                if (token.IsCancellationRequested && fileLogs.IsEmpty)
                {
                    break;
                }

                WaitHandle.WaitAny(handles, 200);
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
        }

        private sealed class AppState(int delayMs, int isPaused, int commandMode)
        {
            public int DelayMs = delayMs;
            public int IsPaused = isPaused;
            public int CommandMode = commandMode;
        }
    }
}
