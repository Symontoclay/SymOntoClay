using Newtonsoft.Json;
using Spectre.Console;
using SymOntoClay.CLI.Helpers;
using SymOntoClay.Common;
using SymOntoClay.Common.Cancellation;
using SymOntoClay.Core;
using SymOntoClay.DefaultCLIEnvironment;
using SymOntoClay.Monitor.Common;
using SymOntoClay.NLP;
using SymOntoClay.ProjectFiles;
using SymOntoClay.SoundBuses;
using SymOntoClay.StandardFacts;
using SymOntoClay.Threading;
using SymOntoClay.UnityAsset.Core;
using SymOntoClay.UnityAsset.Core.World;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading;

namespace SymOntoClay.CLI
{
    public class CliRunHandler : BaseCLIRunHandler, IPlatformLogger
    {
        public CliRunHandler(AppSettings appSettings)
            : base(appSettings)
        {
        }

        private readonly ConcurrentQueue<string> _logs = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _fileLogs = new ConcurrentQueue<string>();
        private AutoResetEvent _logSignal = new AutoResetEvent(false);
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        private Thread _logWriterThread;

        public void Run(CliCommand command)
        {
            var state = new AppState(isPaused: 0, commandMode: 0);
       
            const string logFilePath = "console-activity.log";

            var inputBuffer = new StringBuilder();
            
            PushLog("[cyan]Started. Press ':' to enter a command or 'p' to pause.[/]");

            _logWriterThread = new Thread(() => RunLogWriter(_fileLogs, logFilePath, _logSignal, _cts.Token))
            {
                IsBackground = true,
                Name = "FileLogWriter"
            };
            _logWriterThread.Start();

            AnsiConsole.Status()
                .Spinner(Spinner.Known.Dots)
                .Start($"Loading {command.InputFile}...", ctx =>
                {
                    CreateWorld(command, _cts, this);
                });

            AnsiConsole.Live(BuildLayout(_logs.ToArray(), state, ""))
                .AutoClear(false)
                .Start(ctx =>
                {
                    while (!_cts.Token.IsCancellationRequested)
                    {
                        if (!Console.IsInputRedirected)
                        {
                            while (Console.KeyAvailable)
                            {
                                var key = Console.ReadKey(intercept: true);
                                HandleKey(key, state, inputBuffer, _logs, PushLog, _cts);
                            }
                        }

                        ctx.UpdateTarget(BuildLayout(_logs.ToArray(), state, inputBuffer.ToString()));
                        Thread.Sleep(50);
                    }
                });

            //throw new NotImplementedException("C0C7BB04-AD35-4CAC-A449-F9EB5D880175");
        }

        private void PushLog(string message)
        {
            var plainTimestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
            var plainText = Markup.Remove(message);

            _logs.Enqueue($"[grey]{DateTime.Now:HH:mm:ss.fff}[/] {message}");
            while (_logs.Count > 14)
            {
                _logs.TryDequeue(out _);
            }

            _fileLogs.Enqueue($"{plainTimestamp} {plainText}");
            _logSignal.Set();
        }

        private void HandleKey(
            ConsoleKeyInfo key,
            AppState state,
            StringBuilder inputBuffer,
            ConcurrentQueue<string> logs,
            Action<string> pushLog,
            CancellationTokenSource cts)
        {
            bool isCommandMode = VolatileEnum.Read(ref state.CommandMode) == InputMode.Command;

            if (!isCommandMode)
            {
                // Hotkey mode
                if (key.Key == ConsoleKey.Oem1 || key.Key == ConsoleKey.Oem2 || key.KeyChar is ':' or '/')
                {
                    inputBuffer.Clear();
                    VolatileEnum.Write(ref state.CommandMode, InputMode.Command);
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
                    VolatileEnum.Write(ref state.CommandMode, InputMode.Normal);
                    break;

                case ConsoleKey.Enter:
                    var rawCommand = inputBuffer.ToString().Trim();
                    inputBuffer.Clear();
                    VolatileEnum.Write(ref state.CommandMode, InputMode.Normal);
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

        private void TogglePause(AppState state, Action<string> pushLog)
        {
            int next = Volatile.Read(ref state.IsPaused) == 1 ? 0 : 1;
            Volatile.Write(ref state.IsPaused, next);
            pushLog(next == 1 ? "[yellow]Paused[/]" : "[green]Resumed[/]");
            Pause();
        }

        private void ExecuteCommand(
            string command,
            AppState state,
            ConcurrentQueue<string> logs,
            Action<string> pushLog,
            CancellationTokenSource cts)
        {
            if (string.IsNullOrWhiteSpace(command))
            { 
                return; 
            }

#if DEBUG
            _globalLogger.Info($"command = {command}");
#endif

            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);

#if DEBUG
            _globalLogger.Info($"parts.Length = {parts.Length}");
#endif

            var verb = parts[0].ToLowerInvariant();

#if DEBUG
            _globalLogger.Info($"verb = {verb}");
#endif

            switch (verb)
            {
                case "pause":
                    Volatile.Write(ref state.IsPaused, 1);
                    pushLog("[yellow]Paused[/]");
                    Pause();
                    break;

                case "resume":
                    Volatile.Write(ref state.IsPaused, 0);
                    pushLog("[green]Resumed[/]");
                    Resume();
                    break;

                case "save":
                    if(parts.Length == 1)
                    {
                        ExecuteSave(state);
                    }
                    else
                    {
                        if(parts.Length == 2)
                        {
                            if(parts[1] == "as")
                            {
                                ExecuteSaveAs(state);
                            }
                        }
                    }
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

        private void ExecuteSave(AppState state)
        {
            try
            {
                Volatile.Write(ref state.IsPaused, 1);
                PushLog("[yellow]Saving[/]");

                var savedFileName = Save();

                PushLog($"[green]Saved to[/]: {savedFileName}");
            }
            finally
            {
                Volatile.Write(ref state.IsPaused, 0);
            }
        }

        private void ExecuteSaveAs(AppState state)
        {
            //var path = PromptSaveAsFileName("output.json");

#if DEBUG
            //_globalLogger.Info($"path = {path}");
#endif

            throw new NotImplementedException("C34BE813-8C81-4614-92C7-888A7FD77A25");
        }

        private static Layout BuildLayout(string[] recentLogs, AppState state, string currentInput)
        {
            bool paused = Volatile.Read(ref state.IsPaused) == 1;
            bool cmdMode = VolatileEnum.Read(ref state.CommandMode) == InputMode.Command;

            var statusLine = paused
                ? $"[yellow]STATUS: PAUSED[/]"
                : $"[green]STATUS: RUNNING[/]";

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
        public void WriteLnRawOutput(string message)
        {
            PushLog($"[yellow]{message}[/]");
            //ConsoleWrapper.WriteOutput(message);
        }

        /// <inheritdoc/>
        public void WriteLnRawTrace(string messagePointId, string message)
        {
            PushLog($"{messagePointId} {message}");
            //ConsoleWrapper.WriteText($"{messagePointId} {message}");
        }

        /// <inheritdoc/>
        public void WriteLnRawDebug(string messagePointId, string message)
        {
            PushLog($"{messagePointId} {message}");
            //ConsoleWrapper.WriteText($"{messagePointId} {message}");
        }

        /// <inheritdoc/>
        public void WriteLnRawInfo(string messagePointId, string message)
        {
            PushLog($"{messagePointId} {message}");
            //ConsoleWrapper.WriteText($"{messagePointId} {message}");
        }

        /// <inheritdoc/>
        public void WriteLnRawWarn(string messagePointId, string message)
        {
            PushLog($"[yellow]{messagePointId} {message}[/]");
            //ConsoleWrapper.WriteText($"{messagePointId} {message}");
        }

        /// <inheritdoc/>
        public void WriteLnRawError(string messagePointId, string message)
        {
            PushLog($"[red]{messagePointId} {message}[/]");
            //ConsoleWrapper.WriteError($"{messagePointId} {message}");
        }

        /// <inheritdoc/>
        public void WriteLnRawFatal(string messagePointId, string message)
        {
            PushLog($"[red]{messagePointId} {message}[/]");
            //ConsoleWrapper.WriteError($"{messagePointId} {message}");
        }

        [DebuggerHidden]
        [BipedEndpoint("*")]
        public void GenericCall(CancellationToken cancellationToken, string methodName, bool isNamedParameters,
            Dictionary<string, object> namedParameters, List<object> positionedParameters)
        {
            Info("D5A20A46-DDFC-4AC3-B92B-0AC3CF0F9015", $"methodName = '{methodName}'");
            Info("F1D58D60-E56E-4547-8BFA-F71073D6DE2A", $"isNamedParameters = {isNamedParameters}");
            Info("1E84AC08-BCBE-4E9A-89C1-F2B5D0832215", $"namedParameters = {JsonConvert.SerializeObject(namedParameters, Formatting.Indented)}");
            Info("08B38DD8-4C1E-47FA-A895-EAF24E0B401A", $"positionedParameters = {JsonConvert.SerializeObject(positionedParameters, Formatting.Indented)}");
        }

        /// <inheritdoc/>
        protected override void OnDisposing()
        {
            _cts.Cancel();
            _logSignal.Set();

            _logWriterThread.Join(TimeSpan.FromSeconds(2));

            _logSignal.Dispose();
            _cts.Dispose();

            base.OnDisposing();
        }

        public enum InputMode: int
        {
            Normal = 0,
            Command = 1,
            SaveAs = 2
        }

        public static class VolatileEnum
        {
            public static InputMode Read(ref int location)
                => (InputMode)Volatile.Read(ref location);

            public static void Write(ref int location, InputMode value)
                => Volatile.Write(ref location, (int)value);
        }

        private sealed class AppState(int isPaused, int commandMode)
        {
            public int IsPaused = isPaused;
            public int CommandMode = commandMode;
        }
    }
}
