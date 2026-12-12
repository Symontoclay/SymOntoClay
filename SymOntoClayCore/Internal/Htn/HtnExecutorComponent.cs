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

using SymOntoClay.ActiveObject.Threads;
using SymOntoClay.Common.Cancellation;
using SymOntoClay.Common.SerializationToImage;
using SymOntoClay.Core.Internal.CodeExecution;
using SymOntoClay.Core.Internal.Compiling;

namespace SymOntoClay.Core.Internal.Htn
{
    public class HtnExecutorComponent: BaseContextComponent, IHtnExecutorComponent,
        IObjectWithPeriodicMethod, IPostDeserializationHandler
    {
        private enum ExecutionState
        {
            Init,
            WaitingForPlanBuilding,
            WaitingForStartPlanExecution,
            WaitingForFinishPlanExecution
        }

        /// <include file = "..\CommonDoc.xml" path='extradoc/method[@name="DeserializationCtor"]/*' />
        private HtnExecutorComponent()
        {
        }

        public HtnExecutorComponent(IEngineContext context, HtnExecutionSettings htnExecutionSettings)
            : base(context.Logger)
        {
            _context = context;
            _planExecutionIterationsMaxCount = htnExecutionSettings?.PlanExecutionIterationsMaxCount;
        }

        /// <inheritdoc/>
        void IPostDeserializationHandler.Handle()
        {
            _executionState = ExecutionState.Init;
        }

        /// <inheritdoc/>
        protected override void LinkWithOtherBaseContextComponents()
        {
            base.LinkWithOtherBaseContextComponents();

            _compiler = _context.Compiler;
        }

        /// <inheritdoc/>
        protected override void Init()
        {
            base.Init();

            _activeObject = new AsyncActivePeriodicObject(_context.ActiveObjectContext, _context.CodeExecutionThreadPool, _context.Logger);
            _activeObject.ObjectWithPeriodicMethod = this;
        }

        private readonly IEngineContext _context;
        private IActivePeriodicObject _activeObject;
        private volatile HtnPlanner _htnPlanner;
        private ICompiler _compiler;
        private volatile ExecutionState _executionState = ExecutionState.Init;
        private volatile HtnPlan _plan;
        private volatile IThreadExecutor _threadExecutor;

        private readonly int? _planExecutionIterationsMaxCount;
        private volatile int _runPlanExecutionIterations;

        public void BeginStarting()
        {
#if DEBUG
            //Info("ED8D9D35-1AB5-4172-A698-0FA8FA1B7D60", "BeginStarting");
#endif

            if(_executionState == ExecutionState.WaitingForFinishPlanExecution)
            {
                //_executionState = ExecutionState.Init;
            }

            _activeObject.Start();
        }

        bool IObjectWithPeriodicMethod.PeriodicHandler(ICancellationContext cancellationContext)
        {
#if DEBUG
            //Info("688B9B84-D31E-4D6C-BB76-439F82430786", $"_planExecutionIterationsMaxCount= {_planExecutionIterationsMaxCount}");
            //Info("EB501AF1-9B30-4D5A-ACD1-C013DF7769B8", $"_executionState = {_executionState}");
#endif

            if (_planExecutionIterationsMaxCount.HasValue && 
                (_executionState == ExecutionState.Init || _executionState == ExecutionState.WaitingForPlanBuilding))
            {
#if DEBUG
                //Info("A45BC6E5-469E-4842-8890-CAC83FAF8CBE", $"_planExecutionIterationsMaxCount = {_planExecutionIterationsMaxCount}");
                //Info("BEF87933-2FF6-4D52-95CE-E938FB8D18AA", $"_runPlanExecutionIterations = {_runPlanExecutionIterations}");
#endif

                if(_runPlanExecutionIterations >= _planExecutionIterationsMaxCount)
                {
#if DEBUG
                    //Info("F57594AA-164C-48AF-A7BA-020E46F0E993", $"_runPlanExecutionIterations >= _planExecutionIterationsMaxCount");
#endif

                    return false;
                }

                _runPlanExecutionIterations++;
            }

            if (_executionState == ExecutionState.Init)
            {
                _htnPlanner = new HtnPlanner(_context);

                if (!_htnPlanner.HasRootTasks)
                {
#if DEBUG
                    //Info("723CD4E5-CCF4-4C1E-AF2D-DCDA776CA721", "!_tasksPlanner.HasRootTasks");
#endif

                    return false;
                }

                _executionState = ExecutionState.WaitingForPlanBuilding;
            }

            if (_executionState == ExecutionState.WaitingForPlanBuilding)
            {
                Logger.StartBuildPlan("584A66AE-6592-4476-AA54-C283C9A65DBE");

                _plan = _htnPlanner.BuildPlan();

                Logger.StopBuildPlan("CEB8C398-CFA8-4869-A6BC-5BFB32F89CBF");

#if DEBUG
                //Info("3271453A-496B-4BE6-8D14-EDF93444E44B", $"_plan = {_plan}");
                //Info("204B2435-FC12-46EB-B869-CADAEB74FD9A", $"_plan = {_plan.ToDbgString()}");
#endif

                _executionState = ExecutionState.WaitingForStartPlanExecution;
            }

            if (_executionState == ExecutionState.WaitingForStartPlanExecution)
            {
                var compiledFunctionBody = _compiler.Compile(_plan);

#if DEBUG
                //Info("4B419A0B-0396-4714-AAA9-4E94F4251178", $"compiledFunctionBody = {compiledFunctionBody.ToDbgString()}");
#endif

                var mainEntity = _context.InstancesStorage.MainEntity;

                var processInitialInfo = new ProcessInitialInfo();
                processInitialInfo.CompiledFunctionBody = compiledFunctionBody;
                processInitialInfo.LocalContext = mainEntity.LocalCodeExecutionContext;
                processInitialInfo.Metadata = mainEntity.CodeItem;
                processInitialInfo.Instance = mainEntity;
                processInitialInfo.ExecutionCoordinator = mainEntity.ExecutionCoordinator;

                _threadExecutor = _context.CodeExecutor.ExecuteAsync(_context.Logger, processInitialInfo);

                _executionState = ExecutionState.WaitingForFinishPlanExecution;
            }

            if (_executionState == ExecutionState.WaitingForFinishPlanExecution)
            {
                var runningStatus = _threadExecutor.RunningStatus;

#if DEBUG
                //Info("8729B582-40C3-431E-9C27-C8413C1F94E0", $"runningStatus = {runningStatus}");
#endif

                if (runningStatus == Threading.ThreadTaskStatus.RanToCompletion ||
                    runningStatus == Threading.ThreadTaskStatus.Canceled ||
                    runningStatus == Threading.ThreadTaskStatus.Faulted)
                {
                    _threadExecutor = null;
                    _executionState = ExecutionState.WaitingForPlanBuilding;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        protected override void OnDisposed()
        {
            _activeObject.Dispose();
            _htnPlanner?.Dispose();
            
            base.OnDisposed();
        }
    }
}
