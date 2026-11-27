using System;

namespace Tube.Cad
{
    public sealed class CadException : Exception
    {
        public string Code { get; }
        public CadException(string code, string message, Exception inner = null) : base(message, inner) { Code = code; }
    }
}
