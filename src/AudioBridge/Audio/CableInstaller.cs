using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace AudioBridge;

internal static class CableInstaller
{
    private const string PackageUrl = "https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip";
    private const string PackageSha256 = "BC44E8974191A5A2427D6C979E2DAB08DBB09925F3F435DFA2F0BA3E45B6EB90";
    private const string SetupName = "VBCABLE_Setup_x64.exe";
    private const int PackageSizeLimit = 4 * 1024 * 1024;

    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    {
        Timeout = TimeSpan.FromSeconds(45),
        MaxResponseContentBufferSize = PackageSizeLimit
    };

    internal static async Task<bool> RunAsync(Action setupStarting)
    {
        byte[] package = await Client.GetByteArrayAsync(PackageUrl).ConfigureAwait(false);
        VerifyPackage(package);

        DirectoryInfo directory = Directory.CreateTempSubdirectory("AudioBridge-VBCABLE-");
        try
        {
            using (var contents = new MemoryStream(package))
            using (var archive = new ZipArchive(contents))
                archive.ExtractToDirectory(directory.FullName);

            setupStarting();
            var start = new ProcessStartInfo(Path.Combine(directory.FullName, SetupName))
            {
                WorkingDirectory = directory.FullName,
                UseShellExecute = true,
                Verb = "runas"
            };
            using Process setup = Process.Start(start) ?? throw new InvalidOperationException("VB-CABLE Setup did not start.");
            await setup.WaitForExitAsync().ConfigureAwait(false);
            return true;
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == 1223)
        {
            return false;
        }
        finally
        {
            try { directory.Delete(recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    internal static void VerifyPackage(byte[] package)
    {
        string hash = Convert.ToHexString(SHA256.HashData(package));
        if (!string.Equals(hash, PackageSha256, StringComparison.Ordinal))
            throw new InvalidDataException("The VB-CABLE download did not match the verified package.");
    }
}
