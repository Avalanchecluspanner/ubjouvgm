using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Exports a ready-to-open ZIP: one top-level project folder containing Assets/, Packages/,
    /// ProjectSettings/ and README.txt. Library/Temp/Logs/IDE files are excluded (Unity regenerates them).
    /// Batch mode: Unity -batchmode -quit -projectPath . -executeMethod Game.Editor.ProjectPackager.ExportFromCommandLine -zipPath out.zip
    /// </summary>
    public static class ProjectPackager
    {
        static readonly string[] IncludeDirectories = { "Assets", "Packages", "ProjectSettings", "docs", "tools" };
        static readonly string[] IncludeRootFiles = { "README.txt", "README.md", ".gitignore" };

        static readonly HashSet<string> ExcludedDirectoryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Library", "Temp", "Logs", "obj", "Build", "Builds", "UserSettings", "MemoryCaptures", "Recordings",
            ".git", ".vs", ".vscode", ".idea", "__MACOSX",
        };

        static readonly HashSet<string> ExcludedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".DS_Store", "Thumbs.db", "desktop.ini",
        };

        static readonly HashSet<string> ExcludedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".csproj", ".sln", ".suo", ".user", ".userprefs", ".pidb", ".pdb", ".mdb", ".opendb", ".tmp", ".zip",
        };

        public static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        [MenuItem("Game/Package/Export Project ZIP…", priority = 100)]
        static void ExportMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AssetDatabase.SaveAssets();

            string folderName = SanitizeName(PlayerSettings.productName);
            string defaultName = $"{folderName}_{DateTime.Now:yyyyMMdd_HHmm}";
            string zipPath = EditorUtility.SaveFilePanel("Export project as ZIP",
                Directory.GetParent(ProjectRoot).FullName, defaultName, "zip");
            if (string.IsNullOrEmpty(zipPath)) return;

            int files = Export(zipPath, folderName);
            EditorUtility.RevealInFinder(zipPath);
            Debug.Log($"Exported {files} files to {zipPath}");
        }

        public static void ExportFromCommandLine()
        {
            string zipPath = null;
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-zipPath") zipPath = args[i + 1];
            if (string.IsNullOrEmpty(zipPath))
                zipPath = Path.Combine(Directory.GetParent(ProjectRoot).FullName, SanitizeName(PlayerSettings.productName) + ".zip");

            AssetDatabase.SaveAssets();
            int files = Export(zipPath, SanitizeName(PlayerSettings.productName));
            Debug.Log($"Exported {files} files to {zipPath}");
        }

        /// <returns>Number of files written.</returns>
        public static int Export(string zipPath, string topFolder)
        {
            string root = ProjectRoot;
            string fullZip = Path.GetFullPath(zipPath);
            if (File.Exists(fullZip)) File.Delete(fullZip);

            int count = 0;
            using (var stream = new FileStream(fullZip, FileMode.CreateNew))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var dir in IncludeDirectories)
                {
                    string full = Path.Combine(root, dir);
                    if (Directory.Exists(full)) count += AddDirectory(zip, root, full, topFolder, fullZip);
                }
                foreach (var file in IncludeRootFiles)
                {
                    string full = Path.Combine(root, file);
                    if (File.Exists(full)) { AddFile(zip, root, full, topFolder); count++; }
                }
            }
            return count;
        }

        static int AddDirectory(ZipArchive zip, string root, string directory, string topFolder, string zipPath)
        {
            int count = 0;
            foreach (var file in Directory.GetFiles(directory))
            {
                string name = Path.GetFileName(file);
                if (ExcludedFileNames.Contains(name) || ExcludedExtensions.Contains(Path.GetExtension(name))) continue;
                if (string.Equals(Path.GetFullPath(file), zipPath, StringComparison.OrdinalIgnoreCase)) continue;
                AddFile(zip, root, file, topFolder);
                count++;
            }
            foreach (var sub in Directory.GetDirectories(directory))
            {
                if (ExcludedDirectoryNames.Contains(Path.GetFileName(sub))) continue;
                count += AddDirectory(zip, root, sub, topFolder, zipPath);
            }
            return count;
        }

        static void AddFile(ZipArchive zip, string root, string file, string topFolder)
        {
            // Forward slashes so the archive extracts correctly on every OS.
            string relative = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Replace('\\', '/');
            var entry = zip.CreateEntry($"{topFolder}/{relative}", System.IO.Compression.CompressionLevel.Optimal);
            entry.LastWriteTime = File.GetLastWriteTime(file);
            using (var input = File.OpenRead(file))
            using (var output = entry.Open())
                input.CopyTo(output);
        }

        static string SanitizeName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) name = "UnityProject";
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace(' ', '_');
        }
    }
}
