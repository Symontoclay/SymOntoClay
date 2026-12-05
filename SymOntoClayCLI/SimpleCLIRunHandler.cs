/*MIT License

Copyright (c) 2020 - 2026 Sergiy Tolkachov

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.*/

using Newtonsoft.Json;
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
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace SymOntoClay.CLI
{
    public class SimpleCliRunHandler : BaseCLIRunHandler
    {
        public SimpleCliRunHandler(AppSettings appSettings)
            : base(appSettings)
        {
        }

        private readonly CancellationTokenSource _cts = new CancellationTokenSource();

        public void Run(CliCommand command)
        {
            if(!command.NoLogo)
            {
                ConsoleWrapper.WriteText($"Loading {command.InputFile}...");
            }

            CreateWorld(command, _cts, new CliPlatformLogger());

            if (command.Timeout.HasValue)
            {
                var timeoutValue = command.Timeout.Value;

                ThreadTask.Run(() => {
                    try
                    {
                        if (timeoutValue > 0)
                        {
                            Thread.Sleep(timeoutValue);
                        }

                        Environment.Exit(0);
                    }
                    catch(Exception e)
                    {
                        _npcLogger.Error("36F19773-BB0C-4216-A713-31CD3502BED9", e);
                    }
                }, GetCancellationTokenSourceContext());
            }
            else
            {
                ConsoleWrapper.WriteText("Press 'exit' and Enter for exit.");
            }

            while(true)
            {
                var inputStr = Console.ReadLine().Trim();

#if DEBUG
                _globalLogger.Info($"inputStr = {inputStr}");
#endif

                ConsoleWrapper.WriteText(inputStr);

                if (inputStr == "exit")
                {
                    ConsoleWrapper.WriteText("Are you sure? Type y/n and press Enter.");

                    inputStr = Console.ReadLine();

                    if(inputStr == "y")
                    {
                        break;
                    }
                }
                else
                {
                    ConsoleWrapper.WriteError("Unknown command! Press 'exit' and Enter for exit.");
                }
            }
        }

        private IMonitorLogger _npcLogger;

        /// <inheritdoc/>
        protected override void OnDisposing()
        {
            _cts.Cancel();
            _cts.Dispose();

            base.OnDisposing();
        }

        [DebuggerHidden]
        [BipedEndpoint("*")]
        public void GenericCall(CancellationToken cancellationToken, string methodName, bool isNamedParameters,
            Dictionary<string, object> namedParameters, List<object> positionedParameters)
        {
            Info("3478400A-0265-48B9-BF32-7B1604251CB3", $"methodName = '{methodName}'");
            Info("5FAD50B6-A6A7-49F1-856F-0F088CF017EE", $"isNamedParameters = {isNamedParameters}");
            Info("91117387-A87E-4392-82FB-BC2AB8343DFA", $"namedParameters = {JsonConvert.SerializeObject(namedParameters, Formatting.Indented)}");
            Info("422B550B-195E-4F52-9C89-9BCE68FA10AF", $"positionedParameters = {JsonConvert.SerializeObject(positionedParameters, Formatting.Indented)}");
        }
    }
}
