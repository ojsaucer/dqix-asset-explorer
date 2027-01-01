using Avalonia;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace DqixAvalonia;

internal static class Program
{
    private const string FfmpegResourceName = "DQIXAssetExplorer.Tools.ffmpeg.exe";
    private const string FfmpegSha256 = "6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d";

    [STAThread]
    public static void Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        if (args.Length == 1 && string.Equals(args[0], "--verify-portable-payload", StringComparison.OrdinalIgnoreCase))
        {
            Environment.ExitCode = VerifyPortablePayload();
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    private static int VerifyPortablePayload()
    {
        try
        {
            var desktop = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(x =>
                string.Equals(x.GetName().Name, "DQIXAssetExplorer", StringComparison.OrdinalIgnoreCase))
                ?? Assembly.Load("DQIXAssetExplorer");
            using var stream = desktop.GetManifestResourceStream(FfmpegResourceName);
            if (stream is null)
            {
                Console.Error.WriteLine($"FFMPEG_RESOURCE_MISSING|{FfmpegResourceName}");
                return 2;
            }

            var hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            Console.WriteLine($"FFMPEG_RESOURCE|{FfmpegResourceName}|{stream.Length}|{hash}");
            if (!string.Equals(hash, FfmpegSha256, StringComparison.OrdinalIgnoreCase)) return 3;

#if WINDOWS
            // Exercise the same manifest selection path used by preparation. In a portable payload,
            // BaseDirectory is Runtime\\app\\<payload-hash>, where the publisher places the manifest.
            var identity = Dqix.Preparation.PreparationIdentityCalculator.Compute(
                AppDomain.CurrentDomain.BaseDirectory, new string('0', 64));
            Console.WriteLine($"PREPARATION_MANIFEST|{identity.Build}|stages={identity.StageKeys.Count}");
            return identity.StageKeys.Count > 0 ? 0 : 5;
#else
            Console.WriteLine("PREPARATION_MANIFEST|unavailable: preparation stage definitions remain in the Windows adapter");
            return 5;
#endif
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"PORTABLE_PAYLOAD_ERROR|{error.GetType().Name}|{error.Message}");
            return 4;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
    }
}
