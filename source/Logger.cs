using System;
using System.IO;
using System.Text;

internal static class Logger
{
    private static readonly object Gate = new object();
    private static readonly string Path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "listenMsg.log");

    internal static void Info(string message) { Write("INFO", message); }
    internal static void Warn(string message) { Write("WARN", message); }
    internal static void Error(string message, Exception error = null)
    {
        Write("ERROR", error == null ? message : message + " | " + error.GetType().Name + ": " + error.Message);
    }

    internal static string Short(string value)
    {
        if (string.IsNullOrEmpty(value)) return "-";
        return value.Length <= 12 ? value : value.Substring(0, 12);
    }

    private static void Write(string level, string message)
    {
        try
        {
            lock (Gate)
            {
                if (File.Exists(Path) && new FileInfo(Path).Length > 2 * 1024 * 1024)
                {
                    string backup = Path + ".1";
                    if (File.Exists(backup)) File.Delete(backup);
                    File.Move(Path, backup);
                }
                File.AppendAllText(Path,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + level + "] " + message + Environment.NewLine,
                    Encoding.UTF8);
            }
        }
        catch (Exception) { }
    }
}
