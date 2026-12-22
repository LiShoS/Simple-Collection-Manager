namespace Scm.Core;
public static class DiagnosticLog
{
    static readonly object Gate = new();
    public static void Write(string dataRoot, string operation, Exception error)
    {
        if (string.IsNullOrWhiteSpace(dataRoot))
            return;
        try
        {
            lock (Gate)
            {
                var dir = Path.Combine(dataRoot, "Logs");
                Directory.CreateDirectory(dir);
                var path = Path.Combine(dir, "SCM.log");
                if (File.Exists(path) && new FileInfo(path).Length > 2 * 1024 * 1024)
                    File.Move(path, path + ".previous", true);
                // Avoid dumping library titles, paths, RPC contents, or exception messages.
                File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O}\t{operation}\t{error.GetType().Name}\t0x{error.HResult:X8}{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
