using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using System.Text.Json;

namespace OcrDesk;

internal static class ExternalOcrEngines
{
    public static async Task<string> RunTesseractAsync(string imagePath)
    {
        var executable = FindTesseractExecutable();
        if (executable is null)
            throw new InvalidOperationException("Tesseract was not found. The app checked PATH and the usual Windows install locations. Close and reopen OcrDesk after installing it, or add the folder containing tesseract.exe to PATH.");

        try
        {
            return await RunProcessAsync(executable, imagePath, "stdout", "-l", "eng", "--oem", "1", "--psm", "6");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException($"Tesseract could not be started from '{executable}'. Check that the installation is complete.", ex);
        }
    }

    private static string? FindTesseractExecutable()
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            candidates.Add(Path.Combine(directory.Trim('"'), "tesseract.exe"));

        foreach (var baseDirectory in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
                 }.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            candidates.Add(Path.Combine(baseDirectory, "Tesseract-OCR", "tesseract.exe"));
            candidates.Add(Path.Combine(baseDirectory, "Programs", "Tesseract-OCR", "tesseract.exe"));
        }

        foreach (var registryView in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, registryView);
                using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (uninstall is null) continue;
                foreach (var subKeyName in uninstall.GetSubKeyNames())
                {
                    using var appKey = uninstall.OpenSubKey(subKeyName);
                    var displayName = appKey?.GetValue("DisplayName") as string;
                    if (displayName?.Contains("Tesseract", StringComparison.OrdinalIgnoreCase) != true) continue;
                    if (appKey?.GetValue("InstallLocation") is string installLocation && !string.IsNullOrWhiteSpace(installLocation))
                        candidates.Add(Path.Combine(installLocation, "tesseract.exe"));
                    if (appKey?.GetValue("DisplayIcon") is string displayIcon)
                        candidates.Add(displayIcon.Trim().Trim('"').Split(',')[0]);
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    public static Task<string> RunRapidOcrAsync(string imagePath)
    {
        const string script = "import json,sys; from rapidocr import RapidOCR; result=RapidOCR(params={'Rec.lang_type':'en'})(sys.argv[1]); print(json.dumps(list(result.txts or []), ensure_ascii=False))";
        return RunPythonOcrAsync("RapidOCR", "rapidocr", script, imagePath);
    }

    public static Task<string> RunPaddleOcrAsync(string imagePath)
    {
        const string script = "import json,sys; from paddleocr import PaddleOCR; engine=PaddleOCR(lang='en',use_doc_orientation_classify=False,use_doc_unwarping=False,use_textline_orientation=False,device='cpu'); results=engine.predict(sys.argv[1]); texts=results[0].json['res']['rec_texts'] if results else []; print(json.dumps(texts,ensure_ascii=False))";
        return RunPythonOcrAsync("PaddleOCR", "paddleocr", script, imagePath);
    }

    private static async Task<string> RunPythonOcrAsync(string engineName, string packageName, string script, string imagePath)
    {
        const string probeScript = "import importlib.util,sys; print('installed' if importlib.util.find_spec(sys.argv[1]) else 'missing')";
        var interpreterFound = false;
        var packageFound = false;
        Exception? lastFailure = null;

        foreach (var command in FindPythonCommands())
        {
            try
            {
                var probeArgs = command.PrefixArguments.Concat(new[] { "-c", probeScript, packageName }).ToArray();
                var probeOutput = await RunProcessAsync(command.Executable, probeArgs);
                interpreterFound = true;
                if (!probeOutput.Contains("installed", StringComparison.Ordinal)) continue;

                packageFound = true;
                try
                {
                    var runArgs = command.PrefixArguments.Concat(new[] { "-c", script, imagePath }).ToArray();
                    var output = await RunProcessAsync(command.Executable, runArgs);
                    return ParseTextLines(engineName, packageName, output);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                    lastFailure = ex;
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
        }

        if (lastFailure is not null)
            throw new InvalidOperationException($"{engineName} was found, but it failed to run. Check its Python dependencies and model installation.\n\n{lastFailure.Message}", lastFailure);
        if (!interpreterFound)
            throw new InvalidOperationException($"Python was not found. Install Python, then close and reopen OcrDesk before using {engineName}.");
        if (!packageFound)
            throw new InvalidOperationException($"The {packageName} package was not found in the Python installations detected by OcrDesk. Install it for the Python interpreter you use, then close and reopen OcrDesk.");
        throw new InvalidOperationException($"{engineName} could not be started.");
    }

    private static string ParseTextLines(string engineName, string packageName, string output)
    {
        var jsonLine = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).LastOrDefault(line => line.TrimStart().StartsWith('['));
        if (jsonLine is null)
            throw new InvalidOperationException($"{engineName} did not return recognized text. Make sure the {packageName} package and its English models are installed.");
        try
        {
            var lines = JsonSerializer.Deserialize<string[]>(jsonLine) ?? [];
            return string.Join(Environment.NewLine, lines.Where(line => !string.IsNullOrWhiteSpace(line)));
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"Could not read the result returned by {engineName}.", ex);
        }
    }

    private static IEnumerable<PythonCommand> FindPythonCommands()
    {
        var commands = new List<PythonCommand>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string executable, params string[] prefixArguments)
        {
            var key = executable + "|" + string.Join(" ", prefixArguments);
            if (seen.Add(key)) commands.Add(new PythonCommand(executable, prefixArguments));
        }

        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
                     .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var cleanDirectory = directory.Trim('"');
            Add(Path.Combine(cleanDirectory, "python.exe"));
            Add(Path.Combine(cleanDirectory, "python3.exe"));
        }

        foreach (var baseDirectory in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Python"),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                     Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
                 }.Where(path => !string.IsNullOrWhiteSpace(path) && Directory.Exists(path)))
        {
            try
            {
                foreach (var directory in Directory.EnumerateDirectories(baseDirectory, "Python*", SearchOption.TopDirectoryOnly))
                    Add(Path.Combine(directory, "python.exe"));
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
        }

        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var registryView in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, registryView);
                using var pythonCore = baseKey.OpenSubKey(@"SOFTWARE\Python\PythonCore");
                if (pythonCore is null) continue;
                foreach (var versionName in pythonCore.GetSubKeyNames())
                {
                    using var installKey = pythonCore.OpenSubKey($@"{versionName}\InstallPath");
                    if (installKey?.GetValue(null) is string installPath && !string.IsNullOrWhiteSpace(installPath))
                        Add(Path.Combine(installPath, "python.exe"));
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }

        Add("py", "-3");
        return commands.Where(command => !Path.IsPathFullyQualified(command.Executable) || File.Exists(command.Executable));
    }

    private sealed record PythonCommand(string Executable, IReadOnlyList<string> PrefixArguments);

    private static async Task<string> RunProcessAsync(string executable, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start()) throw new InvalidOperationException($"Could not start {executable}.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        if (process.ExitCode != 0)
        {
            var detail = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(detail) ? $"{executable} exited with code {process.ExitCode}." : detail.Trim());
        }
        return stdout;
    }
}
