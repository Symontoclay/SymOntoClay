/*MIT License

Copyright (c) 2020 - 2024 Sergiy Tolkachov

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

using SymOntoClay.ActiveObject.EventsCollections;
using SymOntoClay.ActiveObject.EventsInterfaces;
using SymOntoClay.ActiveObject.Pointers;
using SymOntoClay.Common.Cancellation;
using SymOntoClay.Monitor.Common;
using SymOntoClay.Threading;
using System;
using System.Threading.Tasks;

namespace SymOntoClay.ActiveObject.Threads
{
    public class AsyncActivePeriodicObject : IActivePeriodicObject, IDisposable
    {
        /// <include file = "..\CommonDoc.xml" path='extradoc/method[@name="DeserializationCtor"]/*' />
        private AsyncActivePeriodicObject()
        {
        }

        public AsyncActivePeriodicObject(IActiveObjectContext context, ICustomThreadPool threadPool, IMonitorLogger logger)
        {
            _context = context;
            _threadPool = threadPool;
            _cancellationContext = context.CancellationContext;
            _logger = logger;

            context.AddChildActiveObject(this);
        }

        private readonly IActiveObjectContext _context;
        private readonly ICustomThreadPool _threadPool;
        private readonly ICancellationContext _cancellationContext;

        private readonly IMonitorLogger _logger;

        private readonly object _lockObj = new object();

        /// <inheritdoc/>
        public IObjectWithPeriodicMethod ObjectWithPeriodicMethod { get; set; }

        private volatile bool _isWaited;

        /// <inheritdoc/>
        public bool IsWaited => _isWaited;

        private volatile bool _isExited = false;

        /// <inheritdoc/>
        public bool IsActive => !_isExited && !_isWaited;

        private IThreadTaskPointer _task = new ThreadTaskPointer();

        /// <inheritdoc/>
        public IThreadTaskPointer TaskValue
        {
            get
            {
                lock (_lockObj)
                {
                    return _task;
                }
            }
        }

        /// <inheritdoc/>
        public void AddOnCompletedHandler(IOnCompletedActiveObjectHandler handler)
        {
            _onCompletedHandlersCollection.AddHandler(handler);
        }

        /// <inheritdoc/>
        public void RemoveOnCompletedHandler(IOnCompletedActiveObjectHandler handler)
        {
            _onCompletedHandlersCollection.RemoveHandler(handler);
        }

        private OnCompletedActiveObjectHandlersCollection _onCompletedHandlersCollection = new OnCompletedActiveObjectHandlersCollection();

        /// <inheritdoc/>
        public IThreadTaskPointer Start()
        {
#if DEBUG
            //_logger.Info("D20587FB-F4F1-4F26-8BBD-2347ED98A983", "Start");
            //_logger.Info("3290C0C0-C146-411F-AEAA-999BE0312504", $"ObjectWithPeriodicMethod?.GetType()?.FullName = {ObjectWithPeriodicMethod?.GetType()?.FullName}");
#endif

            lock (_lockObj)
            {
#if DEBUG
                //if(ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                //{
                //    _logger.Info("3086F9AE-6384-48AA-9281-CFAEF884B77E", $"_isDisposed = {_isDisposed}");
                //}
                //_logger.Info("8F012609-12D0-48BE-BB8C-12A0C1DA41FE", $"_isDisposed = {_isDisposed}");
#endif

                if (_isDisposed)
                {
                    return _task;
                }

#if DEBUG
                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                //{
                //    _logger.Info("90F9FCF6-98BB-4102-B1C8-108B7F80EDE0", $"_isExited = {_isExited}");
                //    _logger.Info("0B7200AA-0084-4818-A06A-1FD7963D38A6", $"!_isExited = {!_isExited}");
                //}
                //_logger.Info("5BE6C6F3-542A-4AE9-8A5C-4407C2B38A61", $"_isExited = {_isExited}");
                //_logger.Info("3572D1D1-C801-4E46-A4FA-6044E768864B", $"!_isExited = {!_isExited}");
#endif

                if (_isExited)
                {
                    return _task;
                }

                _isExited = false;
                _isWaited = false;

#if DEBUG
                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                //{
                //    _logger.Info("CBF444EE-666A-4E82-BC0D-7046E8C95B40", $"_task.Task?.GetHashCode() = {_task.Task?.GetHashCode()}");
                //    _logger.Info("E2370123-2D0D-4CBE-AB03-765E79042B47", $"_task.Task?.StandardTask?.Status = {_task.Task?.StandardTask?.Status}");
                //}
                //_logger.Info("F1CE2C61-5F5E-44A4-9B2B-264C12EF96F9", $"_task.Task?.GetHashCode() = {_task.Task?.GetHashCode()}");
                //_logger.Info("08C43964-6A78-4F39-8419-9683AE928BBF", $"_task.Task?.StandardTask?.Status = {_task.Task?.StandardTask?.Status}");
#endif

                if(_task.Task != null && _task.Task.StandardTask != null && _task.Task.StandardTask.Status == TaskStatus.Running)
                {
                    return _task;
                }

                var task = new ThreadTask(() => {
                    try
                    {
                        var autoResetEvent = _context.WaitEvent;

                        while (true)
                        {
#if DEBUG
                            //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                            //{
                            //    _logger.Info("FE8D8638-C628-416E-9268-9AE122C3B1ED", "while (true) iteration");
                            //}
#endif

                            if (_cancellationContext.IsCancellationRequested)
                            {
#if DEBUG
                                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                                //{
                                //    _logger.Info("AF044C37-533D-4E98-9774-B049AE8AD59A", "_cancellationContext.IsCancellationRequested");
                                //}
#endif

                                _onCompletedHandlersCollection.Emit();
                                return;
                            }

                            if (_context.IsNeedWaiting)
                            {
#if DEBUG
                                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                                //{
                                //    _logger.Info("365B54E9-B003-4900-BFB1-AFB06CD957FA", "_context.IsNeedWaiting _isWaited = true");
                                //}
#endif

                                _isWaited = true;
                                autoResetEvent.WaitOne();
                                _isWaited = false;

#if DEBUG
                                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                                //{
                                //    _logger.Info("E7E918D9-6023-4E1A-B2B9-8889D37DA555", "_context.IsNeedWaiting _isWaited = false");
                                //}
#endif
                            }

                            if (_isExited)
                            {
#if DEBUG
                                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                                //{
                                //    _logger.Info("93712975-9CCF-44FE-BAF4-7B81F88D290F", "_isExited = true");
                                //}
#endif

                                _onCompletedHandlersCollection.Emit();
                                return;
                            }

                            if (_cancellationContext.IsCancellationRequested)
                            {
#if DEBUG
                                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                                //{
                                //    _logger.Info("3DFB680B-EC1C-4E92-99D3-49461F67278C", "_cancellationContext.IsCancellationRequested = true");
                                //}
#endif

                                _onCompletedHandlersCollection.Emit();
                                return;
                            }

                            if (!ObjectWithPeriodicMethod.PeriodicHandler(_cancellationContext))
                            {
#if DEBUG
                                //if (ObjectWithPeriodicMethod?.GetType()?.FullName == "SymOntoClay.UnityAsset.Core.Internal.DateAndTime.DateTimeProvider")
                                //{
                                //    _logger.Info("82AAB003-9296-4CC9-8B3E-3CE2331C5790", "!ObjectWithPeriodicMethod.PeriodicHandler(_cancellationContext)");
                                //}
#endif

                                _onCompletedHandlersCollection.Emit();
                                return;
                            }
                        }
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception e)
                    {
                        _logger.Error("7CA31B61-20CF-40E5-B275-E68213D00242", e);
                    }

                }, _threadPool, _cancellationContext);

                _task.Task = task;

                task.Start();

                return _task;
            }
        }

        /// <inheritdoc/>
        public void Stop()
        {
            lock (_lockObj)
            {
                if (_isDisposed)
                {
                    return;
                }

                if (_isExited)
                {
                    return;
                }

                _isExited = true;
                _isWaited = false;

                _task.Task = null;
            }
        }

        private bool _isDisposed;

        /// <inheritdoc/>
        public void Dispose()
        {
            lock (_lockObj)
            {
                if (_isDisposed)
                {
                    return;
                }

                _isDisposed = true;

                _isExited = true;

                _context.RemoveChildActiveObject(this);

                _onCompletedHandlersCollection.Clear();

                _task.Task = null;
            }
        }
    }
}
