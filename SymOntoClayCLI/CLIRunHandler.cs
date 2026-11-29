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
    public class CLIRunHandler : BaseCLIRunHandler, IPlatformLogger
    {
#if DEBUG
        private static readonly NLog.ILogger _globalLogger = NLog.LogManager.GetCurrentClassLogger();
#endif

        public CLIRunHandler(AppSettings appSettings)
        {
            _appSettings = appSettings;
        }

        private AppSettings _appSettings;

        private IWorld world;

        private CancellationTokenSourceContext _cancellationTokenSourceContext;

        private string _imagesDir;

        private readonly ConcurrentQueue<string> _logs = new ConcurrentQueue<string>();
        private readonly ConcurrentQueue<string> _fileLogs = new ConcurrentQueue<string>();
        private AutoResetEvent _logSignal = new AutoResetEvent(false);

        public void Run(CLICommand command)
        {
            var state = new AppState(delayMs: 500, isPaused: 0, commandMode: 0);
       
            const string logFilePath = "console-activity.log";

            var inputBuffer = new StringBuilder();
            using var cts = new CancellationTokenSource();

            PushLog("[cyan]Started. Press ':' to enter a command or 'p' to pause.[/]");

            var logWriterThread = new Thread(() => RunLogWriter(_fileLogs, logFilePath, _logSignal, cts.Token))
            {
                IsBackground = true,
                Name = "FileLogWriter"
            };
            logWriterThread.Start();

#if DEBUG
            _globalLogger.Info($"command.InputDir = {command.InputDir}");
            _globalLogger.Info($"command.InputFile = {command.InputFile}");
            _globalLogger.Info($"_appSettings.ImagesDir = {_appSettings.ImagesDir}");
#endif

            var worldSpaceFilesSearcherOptions = new WorldSpaceFilesSearcherOptions()
            {
                InputDir = command.InputDir,
                InputFile = command.InputFile,
                AppName = @"SymOntoClay\CLI"
            };

            var targetFiles = WorldSpaceFilesSearcher.Run(worldSpaceFilesSearcherOptions);

#if DEBUG
            _globalLogger.Info($"targetFiles.ImagesRootDir = {targetFiles.ImagesRootDir}");
#endif

            _cancellationTokenSourceContext = new CancellationTokenSourceContext(cts);

            var invokingInMainThread = DefaultInvokerInMainThreadFactory.Create(_cancellationTokenSourceContext);

            var settings = new WorldSettings();

            settings.CancellationContext = _cancellationTokenSourceContext;

            settings.EnableAutoloadingConvertors = true;

            settings.LibsDirs = new List<string>() { targetFiles.SharedLibsDir, targetFiles.LibsDir };

            if (_appSettings.ImagesDir == null)
            {
                _imagesDir = targetFiles.ImagesRootDir;
            }
            else
            {
                _imagesDir = EVPath.Normalize(_appSettings.ImagesDir);
            }

            settings.ImagesRootDir = _imagesDir;

#if DEBUG
            _globalLogger.Info($"_imagesDir = {_imagesDir}");
            _globalLogger.Info($"settings.ImagesRootDir = {settings.ImagesRootDir}");
#endif

            settings.TmpDir = targetFiles.TmpDir;

            settings.HostFile = targetFiles.WorldFile;

            settings.InvokerInMainThread = invokingInMainThread;

            settings.StandardFactsBuilder = new StandardFactsBuilder();

            settings.SoundBus = new SimpleSoundBus(new SimpleSoundBusSettings
            {
                CancellationContext = _cancellationTokenSourceContext,
                ThreadingSettings = ConfigureSoundBusThreadingSettings()
            });

            if (command.UseNLP)
            {
                var nlpConverterProviderSettings = new NLPConverterProviderSettings();

                var socAssembly = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(p => p.GetName().Name == "soc").Location;

                var assemblyPath = (new FileInfo(socAssembly)).DirectoryName;

                var mainDictPath = Path.Combine(assemblyPath, "Dicts", "BigMainDictionary.dict");

                nlpConverterProviderSettings.DictsPaths = new List<string>() { mainDictPath };

                nlpConverterProviderSettings.CreationStrategy = CreationStrategy.Singleton;

                var nlpConverterProvider = new NLPConverterProvider(nlpConverterProviderSettings);

                settings.NLPConverterProvider = nlpConverterProvider;
            }

            var monitorMessagesDir = Path.Combine(Environment.GetEnvironmentVariable("APPDATA"), "SymOntoClay", "CLI", "NpcMonitorMessages");

            settings.Monitor = new SymOntoClay.Monitor.Monitor(new Monitor.MonitorSettings()
            {
                MessagesDir = monitorMessagesDir,
                PlatformLoggers = new List<IPlatformLogger>() { this },
                Enable = true
            });

            settings.WorldThreadingSettings = ConfigureWorldThreadingSettings();

            var humanoidNpcThreadingSettings = ConfigureHumanoidNpcThreadingSettings();

            settings.HumanoidNpcDefaultThreadingSettings = humanoidNpcThreadingSettings;
            settings.PlayerDefaultThreadingSettings = ConfigurePlayerDefaultThreadingSettings();
            settings.GameObjectDefaultThreadingSettings = ConfigureGameObjectDefaultThreadingSettings();
            settings.PlaceDefaultThreadingSettings = ConfigurePlaceDefaultThreadingSettings();

            var instance = new WorldCore(settings);
            world = instance;

            var platformListener = this;

            var npcSettings = new HumanoidNPCSettings();
            npcSettings.Id = "#020ED339-6313-459A-900D-92F809CEBDC5";
            npcSettings.LogicFile = targetFiles.LogicFile;
            npcSettings.HostListener = platformListener;
            npcSettings.PlatformSupport = new PlatformSupportCLIStub();

            npcSettings.ThreadingSettings = humanoidNpcThreadingSettings;

            var npc = instance.GetHumanoidNPC(npcSettings);

            instance.Start();

            _npcLogger = npc.Logger;

            //implement startup logic here

            try
            {
                AnsiConsole.Live(BuildLayout(_logs.ToArray(), state, ""))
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
                                    HandleKey(key, state, inputBuffer, _logs, PushLog, cts);
                                }
                            }

                            ctx.UpdateTarget(BuildLayout(_logs.ToArray(), state, inputBuffer.ToString()));
                            Thread.Sleep(50);
                        }
                    });
            }
            finally
            {
                cts.Cancel();
                _logSignal.Set();
                //workerThread.Join(TimeSpan.FromSeconds(2));
                logWriterThread.Join(TimeSpan.FromSeconds(2));
                
                world?.Dispose();
                _logSignal.Dispose();
                //_cancellationTokenSourceContext?.Dispose();
            }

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

        private IMonitorLogger _npcLogger;

        private ThreadingSettings ConfigureWorldThreadingSettings()
        {
            return new ThreadingSettings
            {
                AsyncEvents = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 10,
                    MinThreadsCount = 1
                },
                CodeExecution = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 10,
                    MinThreadsCount = 1
                },
                GarbageCollection = new CustomThreadPoolSettings()
                {
                    MaxThreadsCount = 100,
                    MinThreadsCount = 1
                }
            };
        }

        private ThreadingSettings ConfigureHumanoidNpcThreadingSettings()
        {
            return new ThreadingSettings
            {
                AsyncEvents = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 100,
                    MinThreadsCount = 50
                },
                CodeExecution = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 100,
                    MinThreadsCount = 50
                },
                GarbageCollection = new CustomThreadPoolSettings()
                {
                    MaxThreadsCount = 100,
                    MinThreadsCount = 5
                }
            };
        }

        private ThreadingSettings ConfigurePlayerDefaultThreadingSettings()
        {
            return new ThreadingSettings
            {
                AsyncEvents = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 5,
                    MinThreadsCount = 1
                },
                CodeExecution = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 5,
                    MinThreadsCount = 1
                },
                GarbageCollection = new CustomThreadPoolSettings()
                {
                    MaxThreadsCount = 100,
                    MinThreadsCount = 1
                }
            };
        }

        private ThreadingSettings ConfigureGameObjectDefaultThreadingSettings()
        {
            return new ThreadingSettings
            {
                AsyncEvents = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 5,
                    MinThreadsCount = 1
                },
                CodeExecution = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 5,
                    MinThreadsCount = 1
                },
                GarbageCollection = new CustomThreadPoolSettings()
                {
                    MaxThreadsCount = 100,
                    MinThreadsCount = 1
                }
            };
        }

        private ThreadingSettings ConfigurePlaceDefaultThreadingSettings()
        {
            return new ThreadingSettings
            {
                AsyncEvents = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 5,
                    MinThreadsCount = 1
                },
                CodeExecution = new CustomThreadPoolSettings
                {
                    MaxThreadsCount = 5,
                    MinThreadsCount = 1
                },
                GarbageCollection = new CustomThreadPoolSettings()
                {
                    MaxThreadsCount = 100,
                    MinThreadsCount = 1
                }
            };
        }

        private CustomThreadPoolSettings ConfigureSoundBusThreadingSettings()
        {
            return new CustomThreadPoolSettings
            {
                MaxThreadsCount = 100,
                MinThreadsCount = 1
            };
        }

        private CustomThreadPoolSettings ConfigureMonitorThreadingSettings()
        {
            return new CustomThreadPoolSettings
            {
                MaxThreadsCount = 100,
                MinThreadsCount = 10
            };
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
            _npcLogger.Info("3478400A-0265-48B9-BF32-7B1604251CB3", $"methodName = '{methodName}'");
            _npcLogger.Info("5FAD50B6-A6A7-49F1-856F-0F088CF017EE", $"isNamedParameters = {isNamedParameters}");
            _npcLogger.Info("91117387-A87E-4392-82FB-BC2AB8343DFA", $"namedParameters = {JsonConvert.SerializeObject(namedParameters, Formatting.Indented)}");
            _npcLogger.Info("422B550B-195E-4F52-9C89-9BCE68FA10AF", $"positionedParameters = {JsonConvert.SerializeObject(positionedParameters, Formatting.Indented)}");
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
