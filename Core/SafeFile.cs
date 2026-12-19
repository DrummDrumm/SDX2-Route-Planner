using System;
using System.IO;
using System.Text;

namespace SDX2_RoutePlanner;

/// <summary>Saves a file so that a crash part way leaves the old one whole.</summary>
public static class SafeFile
{
    /// <summary>
    /// Writes the text to "name.tmp" beside the file, all the way to the disk, then puts that in the file's place.
    /// Where the swap isn't possible (the file is held open) it writes the file itself.
    /// </summary>
    public static void Write(string path, string text)
    {
        string tmp = path + ".tmp";
        try
        {
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var bytes = new UTF8Encoding(false).GetBytes(text);
                f.Write(bytes, 0, bytes.Length);
                f.Flush(true);
            }
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            File.WriteAllText(path, text);
            try { File.Delete(tmp); } catch { }
        }
    }
}
