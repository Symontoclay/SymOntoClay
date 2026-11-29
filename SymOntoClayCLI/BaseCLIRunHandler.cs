using SymOntoClay.Common.Disposing;

namespace SymOntoClay.CLI
{
    public class BaseCLIRunHandler: Disposable
    {
        /// <inheritdoc/>
        protected override void OnDisposing()
        {
            base.OnDisposing();
        }
    }
}
