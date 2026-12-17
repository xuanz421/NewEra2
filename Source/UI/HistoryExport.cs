using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace NewEra2.UI
{
    internal static class HistoryExport
    {
#if NE2_TESTS
        internal static Action<string> CaptureCopy;
        internal static string TestDirectory;
#endif
        internal static string Folder
        {
            get
            {
#if NE2_TESTS
                if (TestDirectory != null) return TestDirectory;
#endif
                return Path.Combine(Application.persistentDataPath, "NewEra2", "Exports");
            }
        }

        internal static string Copy(string text)
        {
            try
            {
#if NE2_TESTS
                if (CaptureCopy != null) CaptureCopy(text);
                else
#endif
                GUIUtility.systemCopyBuffer = text;
                return "ne2.export.copied";
            }
            catch (Exception error)
            {
                Debug.LogWarning("[NewEra2] Clipboard failed: " + error.Message);
                return "ne2.export.failed";
            }
        }

        internal static string Save(string folder, string text)
        {
            Directory.CreateDirectory(folder);
            string name = $"History-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid().ToString("N").Substring(0, 8)}.md";
            string path = Path.Combine(folder, name);
            string temporary = path + ".tmp";
            bool created = false;
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(text);
                }
                File.Move(temporary, path);
                return name;
            }
            catch
            {
                if (created) File.Delete(temporary);
                throw;
            }
        }
    }
}
