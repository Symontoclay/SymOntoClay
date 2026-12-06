using SymOntoClay.BaseTestLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using TestSandbox.CoreHostListener;

namespace TestSandbox.Handlers
{
    public class GeneralGeneralStopAndStartHandler: BaseGeneralStartHandler
    {
#if DEBUG
        private static readonly NLog.ILogger _globalLogger = NLog.LogManager.GetCurrentClassLogger();
#endif

        private static UnityTestEngineContextFactorySettings CreateUnityTestEngineContextFactorySettings()
        {
            var factorySettings = new UnityTestEngineContextFactorySettings
            {
                UseDefaultNLPSettings = true
            };

            ThreadingSettingsHepler.ConfigureThreadingSettings(factorySettings);

            return factorySettings;
        }

        public GeneralGeneralStopAndStartHandler()
            : base(CreateUnityTestEngineContextFactorySettings())
        {
        }

        public void Run()
        {
            _logger.Info("BAC97020-169C-4DF5-B6CE-48D0635C4BAF", "Begin");

            //var platformListener = new TstPlatformHostListener();
            //var platformListener = new HostMethods_Tests_HostListener();
            //var platformListener = new FullGeneralized_Tests_HostListener();
            var platformListener = new TstBattleRoyaleHostListener();
            //var platformListener = new TstPlatformHostListenerWithDefaultValues();
            //var platformListener = new VeryShortMethod_HostListener();
            //var platformListener = new Exec_Tests_HostListener2();

            var factorySettings = new UnityTestEngineContextFactorySettings();
            factorySettings.HostListener = platformListener;

            factorySettings.Categories = new List<string>() { "elf" };
            factorySettings.EnableCategories = true;

            CreateMainNPC(factorySettings);

            var monitor = _world.Monitor;

            _world.Start();

            var sessionDirectoryFullName = monitor.SessionDirectoryFullName;

            _globalLogger.Info($"sessionDirectoryFullName = {sessionDirectoryFullName}");

            _globalLogger.Info($"_npc.Id = {_npc.Id}");

            var sourceDirectoryName = Path.Combine(sessionDirectoryFullName, _npc.Id);

            _globalLogger.Info($"sourceDirectoryName = {sourceDirectoryName}");

            Thread.Sleep(10000);
            //Thread.Sleep(100000);

            _logger.Info("508A6DCC-5042-4606-885C-5B1A3A8F5DDB", "|||||||||||||");

            _npc.Logger.Output("783AB320-8BBD-4806-874F-943BCFBB4ED7", "|||||||||||||");

            Thread.Sleep(500);

            _world.Stop();

            _npc.Logger.Output("30BA7727-60C6-445E-991A-425608CA4787", "|-|-|-|-|-|-|-|-|-|-|-|-|");
            _logger.Info("50B37E75-6FF8-4F52-841B-FDB76C44419D", "|-|-|-|-|-|-|-|-|-|-|-|-|");

            Thread.Sleep(5000);
            //Thread.Sleep(50000);

            _npc.Logger.Output("28493345-00CF-4C90-A01F-6AF1D686FD88", "=================================================");
            _logger.Info("4F98C4F0-64F4-40F3-AB9F-57FF1A2FE625", "=================================================");

            _world.Start();

            _npc.Logger.Output("8DCBC8E5-6ECE-4F9F-883B-ADEA167425A0", "#############################################");
            _logger.Info("A1A72D58-DFA6-4AD1-A4EB-BD562DD5ADB1", "#############################################");

            //Thread.Sleep(5000);
            Thread.Sleep(50000);

            _logger.Info("541F1D55-28CF-47BF-9578-87A73B2A1B7F", "^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^");

            _world.Dispose();

            _logger.Info("698503AD-355D-4661-93D7-6493789FD4CF", "End");
            /*
            Thread.Sleep(500);
            
            var logsOutputDirectory = Path.Combine(Directory.GetCurrentDirectory(), "logs");

            _globalLogger.Info($"logsOutputDirectory = {logsOutputDirectory}");

            var options = LogFileCreatorOptions.DefaultOptions;

            options.Write(new LogFileCreatorOptions()
            {
                SourceDirectoryName = sourceDirectoryName,
                SerializationMode = TstEngineContextHelper.KindOfSerialization,
                OutputDirectory = logsOutputDirectory,
                DotAppPath = @"%USERPROFILE%\Downloads\Graphviz\bin\dot.exe",
                ToHtml = true,
                Mode = LogFileBuilderMode.StatAndFiles
            });

            _globalLogger.Info($"options = {options}");

            LogFileBuilderApp.Run(options);
            */
            _globalLogger.Info("End");
        }
    }
}
