using System;
using System.IO;

namespace Dqix.Preparation
{
    /// <summary>
    /// A preparation that was refused before it changed anything: a link in the path, another process
    /// on the same build, or an attempt that cannot be recovered. The message is the whole report, so a
    /// switch that runs outside the program's handler prints one line and no stack trace. It derives
    /// from <see cref="IOException"/> so every existing handler still sees it.
    /// </summary>
    public sealed class PreparationRefusedException : IOException
    {
        public PreparationRefusedException(string message, Exception inner) : base(message, inner) { }

        public override string ToString()
        {
            return Message;
        }
    }
}
