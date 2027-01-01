using SymOntoClay.Common;
using SymOntoClay.Common.Cancellation;
using SymOntoClay.Common.Disposing;
using SymOntoClay.Core;
using SymOntoClay.Core.Internal.CodeModel;
using SymOntoClay.CoreHelper.SerializationToImage;
using SymOntoClay.DefaultCLIEnvironment;
using SymOntoClay.Monitor.Common;
using SymOntoClay.NLP;
using SymOntoClay.NLP.Internal.PhraseStructure;
using SymOntoClay.ProjectFiles;
using SymOntoClay.SoundBuses;
using SymOntoClay.StandardFacts;
using SymOntoClay.Threading;
using SymOntoClay.UnityAsset.Core;
using SymOntoClay.UnityAsset.Core.World;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

namespace SymOntoClay.CLI
{
    public class BaseCLIRunHandler: Disposable
    {
#if DEBUG
        protected static readonly NLog.ILogger _globalLogger = NLog.LogManager.GetCurrentClassLogger();
#endif

        protected BaseCLIRunHandler(AppSettings appSettings)
        {
            _appSettings = appSettings;
        }

        private AppSettings _appSettings;

        private IWorld _world;

        private CancellationTokenSourceContext _cancellationTokenSourceContext;

        private string _imagesDir;

        private IMonitorLogger _npcLogger;

        protected void CreateWorld(CliCommand command, CancellationTokenSource cts, IPlatformLogger platformLogger)
        {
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
                PlatformLoggers = new List<IPlatformLogger>() { platformLogger },
                Enable = true
            });

            settings.WorldThreadingSettings = ConfigureWorldThreadingSettings();

            var humanoidNpcThreadingSettings = ConfigureHumanoidNpcThreadingSettings();

            settings.HumanoidNpcDefaultThreadingSettings = humanoidNpcThreadingSettings;
            settings.PlayerDefaultThreadingSettings = ConfigurePlayerDefaultThreadingSettings();
            settings.GameObjectDefaultThreadingSettings = ConfigureGameObjectDefaultThreadingSettings();
            settings.PlaceDefaultThreadingSettings = ConfigurePlaceDefaultThreadingSettings();

            var instance = new WorldCore(settings);
            _world = instance;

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
        }

        protected void LoadFromImage(CliCommand command, CancellationTokenSource cts, IPlatformLogger platformLogger)
        {
            throw new NotImplementedException("C1503052-244F-477F-B6BD-250E4773EEE3");
        }

        protected CancellationTokenSourceContext GetCancellationTokenSourceContext()
        {
            return _cancellationTokenSourceContext;
        }

        protected void Pause()
        {
            _world.Stop();
            //throw new NotImplementedException("18DB1E13-F40B-49E0-B710-A38DAC0AF176");
        }

        protected void Resume()
        {
            _world.Start();
            //throw new NotImplementedException("D6ACC45E-137B-413B-A216-9385B4D63125");
        }

        protected string Save()
        {
            var fileName = $"Img_{DateTime.Now:yyyyMMdd_HHmmss}.pckg";

            return SaveAs(fileName);
        }

        protected string SaveAs(string fileName)
        {
#if DEBUG
            //_globalLogger.Info($"fileName = {fileName}");
            //_globalLogger.Info($"_imagesDir = {_imagesDir}");
#endif

            if(!Directory.Exists(_imagesDir))
            {
                Directory.CreateDirectory(_imagesDir);
            }

            var filePath = Path.Combine(_imagesDir, fileName);

#if DEBUG
            //_globalLogger.Info($"filePath = {filePath}");
#endif

            var baseTempPath = Path.Combine(Directory.GetCurrentDirectory(), "Temp");

            if (!Directory.Exists(baseTempPath))
            {
                Directory.CreateDirectory(baseTempPath);
            }

#if DEBUG
            //_globalLogger.Info($"baseTempPath = {baseTempPath}");
#endif

            var serializationSettings = new SerializationToImageSettings();
            serializationSettings.ImageFileName = filePath;
            serializationSettings.BaseTempPath = baseTempPath;
            serializationSettings.ResumeAfterSerialization = true;

#if DEBUG
            //_globalLogger.Info($"serializationSettings = {serializationSettings}");
#endif

            _world.SaveToImage(serializationSettings);

            //throw new NotImplementedException("C2F93CD5-5EAA-4AA4-BC44-0CA934CDC870");

            return filePath;
        }

        /// <inheritdoc/>
        protected override void OnDisposing()
        {
            _cancellationTokenSourceContext?.Cancel();
            _world?.Dispose();
            _cancellationTokenSourceContext?.Dispose();

            base.OnDisposing();
        }

        protected virtual ThreadingSettings ConfigureWorldThreadingSettings()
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

        protected virtual ThreadingSettings ConfigureHumanoidNpcThreadingSettings()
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

        protected virtual ThreadingSettings ConfigurePlayerDefaultThreadingSettings()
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

        protected virtual ThreadingSettings ConfigureGameObjectDefaultThreadingSettings()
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

        protected virtual ThreadingSettings ConfigurePlaceDefaultThreadingSettings()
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

        protected virtual CustomThreadPoolSettings ConfigureSoundBusThreadingSettings()
        {
            return new CustomThreadPoolSettings
            {
                MaxThreadsCount = 100,
                MinThreadsCount = 1
            };
        }

        protected virtual CustomThreadPoolSettings ConfigureMonitorThreadingSettings()
        {
            return new CustomThreadPoolSettings
            {
                MaxThreadsCount = 100,
                MinThreadsCount = 10
            };
        }

        protected void Info(string messagePointId, string message,
            [CallerMemberName] string memberName = "",
            [CallerFilePath] string sourceFilePath = "",
            [CallerLineNumber] int sourceLineNumber = 0)
        {
            _npcLogger.Info(messagePointId, message, memberName, sourceFilePath, sourceLineNumber);
        }

        protected bool IsLoadingFromImage(CliCommand command)
        {
            if(!string.IsNullOrEmpty(command.InputFile) && command.InputFile.EndsWith(".pckg"))
            {
                return true;
            }

            return false;
        }
    }
}
