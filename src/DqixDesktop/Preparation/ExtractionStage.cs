using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>The extraction stage: unpack the ROM into UNPACKED.</summary>
    public static class ExtractionStage
    {
        public static string Run(DqixRomIdentity rom, string dataDirectory, Action<string> progress, CancellationToken token)
        {
            if (rom == null) throw new InvalidDataException("The extraction stage needs the ROM identity.");
            token.ThrowIfCancellationRequested();
            int files = DqixRomImport.ExtractRom(rom, rom.Path, dataDirectory, token, progress);
            return files.ToString(CultureInfo.InvariantCulture) + " files written.";
        }
    }
}
