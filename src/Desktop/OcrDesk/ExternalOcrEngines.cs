using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace OcrDesk;

internal static class ExternalOcrEngines
{
    public static async Task<string> RunTesseractAsync(string imagePath)
    {
        try
        {
            return await RunProcessAsync("tesseract", imagePath, "stdout", "-l", "eng", "--oem", "1", "--psm", "6");
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException("Tesseract was not found. Install Tesseract 5 and make sure tesseract.exe is available on PATH.", ex);
        }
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
        string output;
        try
        {
            output = await RunProcessAsync("python", "-c", script, imagePath);
        }
        catch (Win32Exception)
        {
            try { output = await RunProcessAsync("py", "-3", "-c", script, imagePath); }
            catch (Win32Exception ex)
            {
                throw new InvalidOperationException($"Python was not found. Install Python and the {engineName} package before using this engine.", ex);
            }
        }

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
