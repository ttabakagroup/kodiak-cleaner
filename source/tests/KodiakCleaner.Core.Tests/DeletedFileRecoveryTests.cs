using System.IO.Compression;
using KodiakCleaner.Core.Tools;

namespace KodiakCleaner.Core.Tests;

/// <summary>
/// Deleted File Recovery against a small NTFS image (mkntfs, 4 KB clusters, filled and emptied through ntfs-3g): Docs\letter.txt (49 bytes,
/// kept inside its record) and Docs\photo.bin (300,000 bytes of (i*7+3) % 251) were deleted; keep.txt stays.
/// </summary>
public class DeletedFileRecoveryTests
{
    private static string Image()
    {
        var gz = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ntfs-deleted-files.img.gz");
        var img = Path.Combine(Path.GetTempPath(), "kc-ntfs-del-" + Guid.NewGuid().ToString("N") + ".img");
        using (var input = new GZipStream(File.OpenRead(gz), CompressionMode.Decompress))
        using (var output = File.Create(img))
            input.CopyTo(output);
        return img;
    }

    [Fact]
    public void FindsDeletedFilesWithTheirFolderAndRecoversThemExactly()
    {
        var img = Image();
        var dir = Directory.CreateTempSubdirectory("kc-recover-").FullName;
        try
        {
            var files = DeletedFileRecovery.Scan(img)!;
            Assert.NotNull(files);
            Assert.DoesNotContain(files, f => f.Name == "keep.txt");
            var letter = Assert.Single(files, f => f.Name == "letter.txt");
            var photo = Assert.Single(files, f => f.Name == "photo.bin");
            Assert.Equal(@"\Docs", photo.Folder);
            Assert.Equal(300_000, photo.Size);
            Assert.Equal(RecoveryChance.Good, photo.Chance);
            Assert.Equal(RecoveryChance.Good, letter.Chance);

            var target = DeletedFileRecovery.FreeName(dir, photo.Name);
            DeletedFileRecovery.Recover(img, photo, target);
            var bytes = File.ReadAllBytes(target);
            Assert.Equal(Enumerable.Range(0, 300_000).Select(i => (byte)((i * 7 + 3) % 251)).ToArray(), bytes);

            var note = DeletedFileRecovery.FreeName(dir, letter.Name);
            DeletedFileRecovery.Recover(img, letter, note);
            Assert.Equal("Dear Ted, this tiny note stays inside the record.", File.ReadAllText(note));

            Assert.EndsWith("photo (2).bin", DeletedFileRecovery.FreeName(dir, "photo.bin"));
            Assert.False(Directory.EnumerateFiles(dir, "*.kodiak-part").Any());
        }
        finally
        {
            File.Delete(img);
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void RefusesToSaveOnTheScannedDrive()
    {
        if (!OperatingSystem.IsWindows()) return;
        // The build machine may have no D: or E:, so each drive's ID comes from its letter here.
        static string? Id(string path) => Path.GetPathRoot(path)?.Substring(0, 1);
        Assert.NotNull(DeletedFileRecovery.TargetProblem(@"D:\Recovered", @"D:\", Id));
        Assert.Null(DeletedFileRecovery.TargetProblem(@"E:\Recovered", @"D:\", Id));
        // A drive whose ID can't be read is refused, never guessed.
        Assert.NotNull(DeletedFileRecovery.TargetProblem(@"E:\Recovered", @"D:\", _ => null));
    }

    [Fact]
    public void NeverOpensTheDriveForWriting()
    {
        var src = File.ReadAllText(Repo.File(["src", "KodiakCleaner.Core", "Tools", "DeletedFileRecovery.cs"]));
        Assert.DoesNotContain("FileAccess.Write, FileShare.ReadWrite", src);
        Assert.Equal(2, System.Text.RegularExpressions.Regex.Matches(src, @"File\.OpenHandle\(volume, FileMode\.Open, FileAccess\.Read,").Count);
        Assert.DoesNotContain("FileAccess.ReadWrite", src);
    }

    [Fact]
    public void NotNtfsIsNull()
    {
        var f = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(f, new byte[8192]);
            Assert.Null(DeletedFileRecovery.Scan(f));
        }
        finally { File.Delete(f); }
    }
}
