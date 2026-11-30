using System;
using System.Collections.Generic;
using System.IO;

namespace AeroSpot.Core.Search
{
    public static class PathFilter
    {
        private static readonly string WindowsDirLower = NormalizeDirLower(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
        private static readonly string WindowsDirWithSlashLower = string.IsNullOrEmpty(WindowsDirLower) ? string.Empty : WindowsDirLower + "\\";
        private static readonly string ProgramFilesWithSlashLower = NormalizeDirWithSlashLower(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
        private static readonly string ProgramFilesX86WithSlashLower = NormalizeDirWithSlashLower(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));

        private static string NormalizeDirLower(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            return path.Trim().Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();
        }

        private static string NormalizeDirWithSlashLower(string? path)
        {
            string norm = NormalizeDirLower(path);
            return string.IsNullOrEmpty(norm) ? string.Empty : norm + "\\";
        }

        private static HashSet<char> _allowedDriveLetters = InitializeDefaultDrives();

        private static HashSet<char> InitializeDefaultDrives()
        {
            var set = new HashSet<char>();
            foreach (var d in Config.AppConfig.GetDefaultIncludedDrives())
            {
                if (!string.IsNullOrWhiteSpace(d))
                {
                    char c = char.ToUpperInvariant(d.Trim()[0]);
                    set.Add(c);
                    set.Add(char.ToLowerInvariant(c));
                }
            }
            return set;
        }

        private static List<string> _excludedSegments = new List<string>
        {
            @"\steamlibrary\",
            @"\epic games\",
            @"\appdata\local\temp\",
            @"\$recycle.bin\",
            @"\system volume information\",
            @"\.git\",
            @"\node_modules\",
            @"\obj\",
            @"\bin\"
        };

        private static readonly string[] AllowedWindowsExecutables = new[]
        {
            "notepad.exe",
            "calc.exe",
            "cmd.exe",
            "explorer.exe",
            "taskmgr.exe",
            "regedit.exe",
            "mspaint.exe",
            "wt.exe",
            "cleanmgr.exe",
            "snippingtool.exe"
        };

        public static void Configure(IEnumerable<string> drives, IEnumerable<string>? exclusions = null)
        {
            var newDrives = new HashSet<char>();
            foreach (var d in drives)
            {
                if (!string.IsNullOrWhiteSpace(d))
                {
                    char c = char.ToUpperInvariant(d.Trim()[0]);
                    newDrives.Add(c);
                    newDrives.Add(char.ToLowerInvariant(c));
                }
            }
            if (newDrives.Count > 0)
            {
                _allowedDriveLetters = newDrives;
            }

            if (exclusions != null)
            {
                var newExclusions = new List<string>();
                foreach (var exc in exclusions)
                {
                    if (!string.IsNullOrWhiteSpace(exc))
                    {
                        string s = exc.Trim().Replace('/', '\\').ToLowerInvariant();
                        if (!s.StartsWith('\\')) s = "\\" + s;
                        if (!s.EndsWith('\\')) s = s + "\\";
                        newExclusions.Add(s);
                    }
                }
                _excludedSegments = newExclusions;
            }
        }

        public static void ResetToDefault()
        {
            _allowedDriveLetters = InitializeDefaultDrives();
            _excludedSegments = new List<string>
            {
                @"\steamlibrary\",
                @"\epic games\",
                @"\appdata\local\temp\",
                @"\$recycle.bin\",
                @"\system volume information\",
                @"\.git\",
                @"\node_modules\",
                @"\obj\",
                @"\bin\"
            };
        }

        public static bool IsPathAllowed(string fullPath)
        {
            if (string.IsNullOrWhiteSpace(fullPath)) return false;

            string normalized = fullPath.Trim().Replace('/', '\\');

            // 1. Vincolo volumi: ammessi rigorosamente ed esclusivamente i dischi configurati
            if (normalized.Length < 3 || normalized[1] != ':' || normalized[2] != '\\')
            {
                return false;
            }

            char driveLetter = normalized[0];
            if (!_allowedDriveLetters.Contains(driveLetter))
            {
                return false;
            }

            string lower = normalized.ToLowerInvariant();
            string lowerWithSlash = lower.EndsWith('\\') ? lower : lower + "\\";
            bool isProgramFiles = IsUnderProgramFiles(lowerWithSlash);

            // 2. Esclusioni di specifica sui confini di segmento
            foreach (var segment in _excludedSegments)
            {
                // Non applicare le esclusioni da sviluppo \bin\ e \obj\ ai programmi installati in Program Files / Program Files (x86)
                // (es. C:\Program Files\obs-studio\bin\64bit\obs64.exe)
                if (isProgramFiles && (string.Equals(segment, @"\bin\", StringComparison.OrdinalIgnoreCase) ||
                                       string.Equals(segment, @"\obj\", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (lowerWithSlash.Contains(segment))
                {
                    return false;
                }
            }

            // 2b. Esclusione file spazzatura, metadati AppleDouble macOS, file temporanei e collegamenti (.lnk / .url)
            string fileName = Path.GetFileName(lower);
            if (!string.IsNullOrEmpty(fileName))
            {
                if (fileName.StartsWith("._", StringComparison.OrdinalIgnoreCase) ||
                    fileName.StartsWith("~$", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fileName, ".ds_store", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fileName, "thumbs.db", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(fileName, "desktop.ini", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                string ext = Path.GetExtension(fileName);
                if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            // 3. Trattamento speciale cartella Windows: escluso dalla scansione generale
            if (!string.IsNullOrEmpty(WindowsDirLower) &&
                (lower.StartsWith(WindowsDirWithSlashLower) || lower == WindowsDirLower))
            {
                foreach (var exe in AllowedWindowsExecutables)
                {
                    if (string.Equals(fileName, exe, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                return false;
            }

            return true;
        }

        public static bool IsReparsePointOrJunction(FileAttributes attributes)
        {
            return (attributes & FileAttributes.ReparsePoint) != 0;
        }

        private static bool IsUnderProgramFiles(string lowerWithSlash)
        {
            if (lowerWithSlash.Contains(@":\program files\") || lowerWithSlash.Contains(@":\program files (x86)\"))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(ProgramFilesWithSlashLower) && lowerWithSlash.StartsWith(ProgramFilesWithSlashLower))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(ProgramFilesX86WithSlashLower) && lowerWithSlash.StartsWith(ProgramFilesX86WithSlashLower))
            {
                return true;
            }

            return false;
        }

        public static IEnumerable<string> GetAllowedDriveLetters()
        {
            var list = new List<string>();
            foreach (var c in _allowedDriveLetters)
            {
                if (char.IsUpper(c)) list.Add(c.ToString());
            }
            return list;
        }

        public static IEnumerable<string> GetExcludedSegments()
        {
            return _excludedSegments.ToArray();
        }

        private static readonly HashSet<string> ExcludedSystemDriveRootFolders = new(StringComparer.OrdinalIgnoreCase)
        {
            "Windows",
            "Users",
            "Program Files",
            "Program Files (x86)",
            "ProgramData",
            "Recovery",
            "PerfLogs",
            "MSOCache",
            "Drivers",
            "Intel",
            "AMD",
            "NVIDIA",
            "OneDriveTemp",
            "Config.Msi",
            "Documents and Settings",
            "$Recycle.Bin",
            "System Volume Information",
            "Windows.old",
            "$Windows.~BT",
            "$Windows.~WS",
            "ESD"
        };

        /// <summary>
        /// Determina se una cartella nella radice del disco di sistema è una cartella personalizzata dell'utente idonea all'indicizzazione.
        /// </summary>
        public static bool IsCustomSystemDriveRootEligible(string folderName, FileAttributes attributes)
        {
            if (string.IsNullOrWhiteSpace(folderName) ||
                folderName.StartsWith('$') ||
                folderName.StartsWith('.'))
            {
                return false;
            }

            if ((attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) != 0)
            {
                return false;
            }

            return !ExcludedSystemDriveRootFolders.Contains(folderName);
        }

        public static IEnumerable<string> GetWhitelistedScanRoots()
        {
            var roots = new List<string>();
            string? rootTrimmed = Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\', ':');
            char sysDriveChar = !string.IsNullOrEmpty(rootTrimmed) ? char.ToUpperInvariant(rootTrimmed[0]) : 'C';

            // Aggiungi le radici dei dischi configurati abilitati (escludendo l'unità di sistema gestita selettivamente sotto)
            foreach (var d in _allowedDriveLetters)
            {
                if (char.IsUpper(d))
                {
                    string rootPath = $"{d}:\\";
                    if (d != sysDriveChar && Directory.Exists(rootPath))
                    {
                        roots.Add(rootPath);
                    }
                }
            }

            // Radici pertinenti sull'unità di sistema (applicazioni, menu start, cartelle utente e cartelle personalizzate in C:\)
            if (_allowedDriveLetters.Contains(sysDriveChar) || _allowedDriveLetters.Contains(char.ToLowerInvariant(sysDriveChar)))
            {
                AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
                AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
                AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu));
                AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.StartMenu));
                AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.Desktop));
                AddIfExists(roots, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(userProfile))
                {
                    AddIfExists(roots, Path.Combine(userProfile, "Downloads"));
                    AddIfExists(roots, Path.Combine(userProfile, "Pictures"));
                    AddIfExists(roots, Path.Combine(userProfile, "Videos"));
                    AddIfExists(roots, Path.Combine(userProfile, "Music"));
                }

                // Include automaticamente le cartelle personalizzate non di sistema nella radice del disco di sistema (es. C:\Programmi_miei, C:\Progetti)
                try
                {
                    var sysRootDir = new DirectoryInfo($"{sysDriveChar}:\\");
                    if (sysRootDir.Exists)
                    {
                        var enumOpts = new EnumerationOptions
                        {
                            IgnoreInaccessible = true,
                            ReturnSpecialDirectories = false
                        };

                        foreach (var dir in sysRootDir.EnumerateDirectories("*", enumOpts))
                        {
                            if (!IsCustomSystemDriveRootEligible(dir.Name, dir.Attributes))
                            {
                                continue;
                            }

                            bool alreadyIncluded = false;
                            foreach (var existing in roots)
                            {
                                if (string.Equals(existing, dir.FullName, StringComparison.OrdinalIgnoreCase))
                                {
                                    alreadyIncluded = true;
                                    break;
                                }
                            }

                            if (!alreadyIncluded)
                            {
                                AddIfExists(roots, dir.FullName);
                            }
                        }
                    }
                }
                catch { }
            }

            return roots;
        }

        private static void AddIfExists(List<string> list, string path)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path) && IsPathAllowed(path))
            {
                list.Add(path);
            }
        }
    }
}
