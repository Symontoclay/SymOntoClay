using SymOntoClay.Common;
using SymOntoClay.Common.DebugHelpers;
using System.Text;

namespace SymOntoClay.CoreHelper.SerializationToImage
{
    public class SerializationToImageSettings : IObjectToString
    {
        public string ImageFileName { get; set; }
        public string BaseTempPath { get; set; }
        public bool ResumeAfterSerialization { get; set; }

        /// <inheritdoc/>
        public override string ToString()
        {
            return ToString(0u);
        }
        
        /// <inheritdoc/>
        public string ToString(uint n)
        {
            return this.GetDefaultToStringInformation(n);
        }

        /// <inheritdoc/>
        string IObjectToString.PropertiesToString(uint n)
        {
            return PropertiesToString(n);
        }

        protected virtual string PropertiesToString(uint n)
        {
            var spaces = DisplayHelper.Spaces(n);
            var sb = new StringBuilder();

            sb.AppendLine($"{spaces}{nameof(ImageFileName)} = {ImageFileName}");
            sb.AppendLine($"{spaces}{nameof(BaseTempPath)} = {BaseTempPath}");
            sb.AppendLine($"{spaces}{nameof(ResumeAfterSerialization)} = {ResumeAfterSerialization}");

            return sb.ToString();
        }
    }
}
