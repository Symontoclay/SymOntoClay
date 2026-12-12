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

using SymOntoClay.ActiveObject.Pointers;
using SymOntoClay.ActiveObject.Threads;
using SymOntoClay.Common.Cancellation;
using SymOntoClay.Core;
using SymOntoClay.Core.Internal;
using SymOntoClay.Monitor.Common;
using SymOntoClay.Threading;
using System;
using System.Threading;

namespace SymOntoClay.UnityAsset.Core.Internal.DateAndTime
{
    public class DateTimeProvider: BaseLoggedComponent,
        IDateTimeProvider, IDisposable,
        IObjectWithPeriodicMethod
    {
        /// <include file = "..\CommonDoc.xml" path='extradoc/method[@name="DeserializationCtor"]/*' />
        private DateTimeProvider()
        {
        }

        public DateTimeProvider(IMonitorLogger logger, IActiveObjectCommonContext syncContext, ICustomThreadPool threadPool, ICancellationContext cancellationContext)
            : base(logger)
        {
            var activeContext = new ActiveObjectContext(syncContext, cancellationContext);

            _activeObject = new AsyncActivePeriodicObject(activeContext, threadPool, logger)
            {
                ObjectWithPeriodicMethod = this
            };
        }

        private readonly object _lockObj = new object();
        private readonly IActivePeriodicObject _activeObject;
        private ulong _ticks = 0;

        /// <inheritdoc/>
        public float TicksToSecondsMultiplicator => 0.001F;

        /// <inheritdoc/>
        public float SecondsToTicksMultiplicator => 1000F;

        /// <inheritdoc/>
        public float TicksToMillisecondsMultiplicator => 1F;

        /// <inheritdoc/>
        public float MillisecondsToTicksMultiplicator => 1F;

        private int _millisecondsTimeout = 100;
        private ulong _ulongMillisecondsTimeout = 100;

        public void LoadFromSourceCode()
        {
            lock(_lockObj)
            {
                _ticks = 0;
            }
        }

        /// <inheritdoc/>
        public ulong CurrentTicks
        {
            get
            {
                lock(_lockObj)
                {
                    return _ticks;
                }
            }
        }

        bool IObjectWithPeriodicMethod.PeriodicHandler(ICancellationContext cancellationContext)
        {
#if DEBUG
            //Info("54A94EDE-23E1-4DE8-A75D-16F8AC3E2436", "PeriodicHandler called");
#endif

            lock (_lockObj)
            {
                _ticks += _ulongMillisecondsTimeout;
            }

            Thread.Sleep(_millisecondsTimeout);

            return true;
        }
        
        /// <inheritdoc/>
        public IThreadTaskPointer Start()
        {
            return _activeObject.Start();
        }

        /// <inheritdoc/>
        public void Stop()
        {
            _activeObject.Stop();
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _activeObject.Dispose();
        }
    }
}

