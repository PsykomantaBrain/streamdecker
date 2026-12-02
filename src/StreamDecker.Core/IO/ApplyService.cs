using System.IO.Compression;
using StreamDecker.Core.Editing;

namespace StreamDecker.Core.IO;

/// <summary>Writes an <see cref="ApplyPlan"/> to the profile store, backing up the affected profiles first.</summary>
public static class ApplyService
{
    const string BackupPrefix = "apply-";
    const int BackupsKept = 20;

    public static string DefaultBackupFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StreamDecker", "Backups");

    /// <summary>
    /// The Stream Deck app must not be running: it keeps profiles in memory and can overwrite these files.
    /// </summary>
    /// <returns>Path of the backup archive.</returns>
    public static string Execute(ApplyPlan plan, string backupFolder)
    {
        var backupPath = Backup(plan, backupFolder);

        foreach (var (path, image) in plan.Images)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, image.Read());
        }

        foreach (var write in plan.Writes)
        {
            Directory.CreateDirectory(Path.Combine(write.Page.FolderPath, "Images"));
            var temp = write.Page.ManifestPath + ".tmp";
            File.WriteAllBytes(temp, write.Bytes);
            File.Move(temp, write.Page.ManifestPath, overwrite: true);
        }

        foreach (var page in plan.Deletes)
        {
            if (Directory.Exists(page.FolderPath))
                Directory.Delete(page.FolderPath, recursive: true);
        }

        return backupPath;
    }

    static string Backup(ApplyPlan plan, string backupFolder)
    {
        Directory.CreateDirectory(backupFolder);
        var backupPath = Path.Combine(backupFolder, $"{BackupPrefix}{DateTime.Now:yyyy-MM-dd-HHmmss-fff}.zip");

        using (var zip = ZipFile.Open(backupPath, ZipArchiveMode.Create))
        {
            foreach (var profile in plan.Profiles)
            {
                var root = Path.GetDirectoryName(profile.FolderPath)!;
                foreach (var file in Directory.EnumerateFiles(profile.FolderPath, "*", SearchOption.AllDirectories))
                {
                    var entryName = Path.GetRelativePath(root, file).Replace('\\', '/');
                    // Images are already compressed; speed matters more than size here.
                    zip.CreateEntryFromFile(file, entryName, CompressionLevel.Fastest);
                }
            }
        }

        var old = Directory.GetFiles(backupFolder, BackupPrefix + "*.zip")
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .Skip(BackupsKept);
        foreach (var file in old)
            File.Delete(file);

        return backupPath;
    }
}
