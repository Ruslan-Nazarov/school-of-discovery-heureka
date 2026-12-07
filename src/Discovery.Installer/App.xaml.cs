using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace Discovery.Installer;

public partial class App : Application
{
    public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SchoolOfDiscovery";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string[] args = e.Args;
        bool silent = args.Any(a => a.Equals("--silent", StringComparison.OrdinalIgnoreCase));
        bool uninstall = args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase));
        string? customDir = GetArgValue(args, "--install-dir");
        string targetDir = Path.GetFullPath(customDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "SchoolOfDiscovery"));

        if (uninstall)
        {
            RunUninstall(targetDir);
            Shutdown(0);
            return;
        }

        if (silent)
        {
            RunInstall(targetDir, _ => { });
            Shutdown(0);
            return;
        }

        var win = new InstallerWindow(targetDir);
        MainWindow = win;
        win.Show();
    }

    public static void RunInstall(string installDir, Action<string> log)
    {
        Directory.CreateDirectory(installDir);
        log($"Установка в: {installDir}");

        var asm = Assembly.GetExecutingAssembly();
        string? resName = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("payload.zip", StringComparison.OrdinalIgnoreCase));

        if (resName is not null)
        {
            using var stream = asm.GetManifestResourceStream(resName)!;
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            ExtractArchive(archive, installDir);
        }
        else
        {
            string adjacentZip = Path.Combine(AppContext.BaseDirectory, "Discovery-Portable-win-x64.zip");
            if (!File.Exists(adjacentZip))
                throw new FileNotFoundException("Не найден встроенный payload.zip или соседний архив portable.");
            using var archive = ZipFile.OpenRead(adjacentZip);
            ExtractArchive(archive, installDir);
        }

        // Copy installer itself as uninstaller helper
        string setupExe = Environment.ProcessPath ?? "";
        string uninstCopy = Path.Combine(installDir, "Uninstall.exe");
        if (File.Exists(setupExe) && !setupExe.Equals(uninstCopy, StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(setupExe, uninstCopy, overwrite: true);
        }

        var installedFiles = Directory.GetFiles(installDir, "*", SearchOption.AllDirectories);
        File.WriteAllText(Path.Combine(installDir, "uninstall_manifest.json"),
            JsonSerializer.Serialize(new
            {
                product = "Школа открытий (School of Discovery)",
                version = "1.0.0",
                installed_at = DateTimeOffset.UtcNow,
                install_dir = installDir,
                user_data_preserved_dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SchoolOfDiscovery"),
                file_count = installedFiles.Length
            }, new JsonSerializerOptions { WriteIndented = true }));

        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.CreateSubKey(UninstallRegKey);
            key.SetValue("DisplayName", "Школа открытий (School of Discovery)");
            key.SetValue("DisplayVersion", "1.0.0");
            key.SetValue("Publisher", "School of Discovery Project");
            key.SetValue("InstallLocation", installDir);
            key.SetValue("UninstallString", $"\"{uninstCopy}\" --uninstall --install-dir \"{installDir}\"");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        }

        log("Установка успешно завершена! Пользовательские сохранения не затронуты.");
    }

    public static void RunUninstall(string installDir)
    {
        // Delete ONLY application binaries inside installDir; NEVER touch %AppData%\SchoolOfDiscovery user saves!
        if (Directory.Exists(installDir))
        {
            foreach (string file in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    if (!file.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                        File.Delete(file);
                }
                catch { /* ignore locked running self */ }
            }
            foreach (string dir in Directory.GetDirectories(installDir).OrderByDescending(d => d.Length))
            {
                try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
            }
        }

        if (OperatingSystem.IsWindows())
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, throwOnMissingSubKey: false);
        }
    }

    private static void ExtractArchive(ZipArchive archive, string destDir)
    {
        string fullDest = Path.GetFullPath(destDir);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;
            string target = Path.GetFullPath(Path.Combine(fullDest, entry.FullName));
            if (!target.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Path traversal blocked: {entry.FullName}");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
        }
    }

    private static string? GetArgValue(string[] args, string flag)
    {
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }
}
