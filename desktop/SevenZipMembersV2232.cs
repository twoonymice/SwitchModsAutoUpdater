// v2.2.32: extract only linked members from a .7z when the whole archive cannot be extracted.
// Some archives (including the official PPSSPP Switch archive) use compression for unrelated
// assets that the built-in extractor cannot read, while the linked program itself is readable.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace SwitchAutoUpdater
{
    public static partial class EmbeddedSharpCompressV1771
    {
        public static bool TryExtract7zSelectedV2232(string archivePath, string destDir,
            Func<List<string>, Func<string, bool>> choose, out List<string> allFiles, out string error)
        {
            allFiles = new List<string>();
            error = "";
            try
            {
                if (ArchiveExtractV1761.DetectFormat(archivePath) != "7z") { error = "Not a .7z archive."; return false; }
                Assembly a = Load(out error);
                if (a == null) return false;
                Type sz = a.GetType("SharpCompress.Archives.SevenZip.SevenZipArchive");
                MethodInfo open = null;
                if (sz != null)
                    foreach (MethodInfo m in sz.GetMethods(BindingFlags.Public | BindingFlags.Static))
                    {
                        ParameterInfo[] ps = m.GetParameters();
                        if (m.Name == "Open" && ps.Length == 2 && ps[0].ParameterType == typeof(Stream)) { open = m; break; }
                    }
                if (open == null) throw new InvalidOperationException("SharpCompress SevenZipArchive.Open missing");
                string fullDest = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                Directory.CreateDirectory(destDir);
                using (var fs = File.OpenRead(archivePath))
                {
                    object options = Activator.CreateInstance(open.GetParameters()[1].ParameterType);
                    object arc = open.Invoke(null, new object[] { fs, options });
                    using (arc as IDisposable)
                    {
                        var entries = new List<KeyValuePair<string, object>>();
                        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (object e in (IEnumerable)sz.GetProperty("Entries").GetValue(arc, null))
                        {
                            Type et = e.GetType();
                            string key = (string)et.GetProperty("Key").GetValue(e, null);
                            bool isDir = (bool)et.GetProperty("IsDirectory").GetValue(e, null);
                            if (isDir || string.IsNullOrEmpty(key) || key.EndsWith("/") || key.EndsWith("\\")) continue;
                            string rel = key.Replace('\\', '/');
                            while (rel.StartsWith("./", StringComparison.Ordinal)) rel = rel.Substring(2);
                            if (rel.Length == 0 || rel.StartsWith("/", StringComparison.Ordinal) || rel.Contains(":")) continue;
                            string target = Path.GetFullPath(Path.Combine(destDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                            if (!target.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase)) continue;
                            if (!seen.Add(rel)) throw new InvalidDataException("The archive contains duplicate file paths: " + rel);
                            entries.Add(new KeyValuePair<string, object>(rel, e));
                            allFiles.Add(rel);
                        }
                        if (choose == null) return allFiles.Count > 0;
                        Func<string, bool> select = choose(allFiles);
                        int count = 0;
                        foreach (var item in entries)
                        {
                            if (!select(item.Key)) continue;
                            object e = item.Value;
                            Type et = e.GetType();
                            string target = Path.GetFullPath(Path.Combine(destDir, item.Key.Replace('/', Path.DirectorySeparatorChar)));
                            Directory.CreateDirectory(Path.GetDirectoryName(target));
                            long expected = Convert.ToInt64(et.GetProperty("Size").GetValue(e, null));
                            long written = 0;
                            using (var dst = File.Create(target))
                            {
                                if (expected > 0)
                                {
                                    using (var src = (Stream)et.GetMethod("OpenEntryStream", Type.EmptyTypes).Invoke(e, null))
                                    {
                                        if (src == null) throw new InvalidDataException("Could not read " + item.Key);
                                        src.CopyTo(dst);
                                    }
                                }
                                written = dst.Length;
                            }
                            if (written != expected) throw new InvalidDataException("Incomplete file in archive: " + item.Key);
                            count++;
                        }
                        if (count == 0) { error = "The linked file was not found in the archive."; return false; }
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                while (ex is TargetInvocationException && ex.InnerException != null) ex = ex.InnerException;
                error = ex.Message;
                return false;
            }
        }
    }
}
