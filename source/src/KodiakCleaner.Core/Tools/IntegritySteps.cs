using System.Text.RegularExpressions;
using KodiakCleaner.Core.Util;

namespace KodiakCleaner.Core.Tools;

/// <summary>
/// Reads Windows' chkdsk, sfc and DISM output line by line and says, in plain words, which step each is on and how long that
/// step usually takes (Ted, 2026-12-09: the Drive File System check sat at 99% for a long time with no word of why).
/// chkdsk's "Total" reaches 99% at the end of its last numbered stage, then checks the change journal (USN journal) with no
/// overall percentage, so that part shows its own step and a moving bar instead of a frozen 99%.
/// </summary>
public static partial class IntegritySteps
{
    /// <summary>What a line changed: a new step, whether the overall percentage still means anything, and this step's own percent.</summary>
    public sealed record Update(TaskStep? Step, bool? OverallPercent, int? StepPercent);

    // ---------- chkdsk ----------

    /// <summary>The drive chkdsk is working on, for the estimates (sizes in bytes).</summary>
    public sealed record ChkdskDrive(string Letter, string FileSystem, long Size, long Used, MediaKind Kind, bool Repair, bool BadSectors);

    /// <summary>Follows one chkdsk run. Feed it every line; it answers only when something changed.</summary>
    public sealed class ChkdskReader(ChkdskDrive drive)
    {
        private int _stage;
        private string _phase = "";

        public ChkdskDrive Drive => drive;
        public bool Ntfs => drive.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase);
        /// <summary>chkdsk's numbered stages: 3, or 5 when it also looks for bad sectors (/r).</summary>
        public int Stages => Ntfs ? (drive.Repair && drive.BadSectors ? 5 : 3) : 0;
        /// <summary>Steps shown: the stages plus the change journal check.</summary>
        public int Steps => Ntfs ? Stages + 1 : 2;

        /// <summary>The step shown before chkdsk prints anything.</summary>
        public TaskStep First() => Make("start", "Opening the drive",
            drive.Repair
                ? "Windows' chkdsk is locking the drive so nothing changes while it repairs. Close any files open on it."
                : "Windows' chkdsk takes a snapshot of the drive so it can check it while you keep working.",
            StepTime.Range(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30)), 0);

        public Update? Read(string line)
        {
            var t = line.Trim();
            var stage = StageRx().Match(t);
            if (stage.Success && int.TryParse(stage.Groups[1].Value, out var n))
            {
                _stage = n;
                _phase = "stage" + n;
                return new Update(StageStep(n, stage.Groups[2].Value), true, null);
            }
            if (Has(t, "Usn Journal") && Has(t, "verifying"))
            {
                _phase = "usn";
                return new Update(UsnStep(), false, null);
            }
            if (Has(t, "Windows is verifying files and folders") || Has(t, "verifying files and folders"))
            {
                _phase = "fatfiles";
                return new Update(Make("fat.files", "Checking files and folders",
                    "Windows reads every folder and checks each file's entry and the chain of blocks it uses on the drive.",
                    Estimate(MetadataTime(1.0)), 1), true, null);
            }
            if (Has(t, "verifying free space") || Has(t, "Windows is verifying free space"))
            {
                _phase = "fatfree";
                return new Update(Make("fat.free", "Checking free space",
                    "Windows checks that the blocks marked free aren't used by any file.",
                    StepTime.Range(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2)), 2), false, null);
            }
            if (Has(t, "Windows has scanned the file system") || Has(t, "Windows has made corrections") || Has(t, "Windows has checked the file system")
                || Has(t, "found problems") && Has(t, "file system"))
            {
                if (_phase == "summary") return null;
                _phase = "summary";
                return new Update(Make("summary", "Finishing up",
                    "Windows is adding up the space used by files, indexes and free space for its summary. Almost done.",
                    StepTime.Range(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30)), 0), false, null);
            }
            if (_phase == "usn" && StagePercentRx().Match(t) is { Success: true } sp && int.TryParse(sp.Groups[1].Value, out var p) && p is >= 0 and <= 100)
                return new Update(null, false, p);
            return null;
        }

        /// <summary>chkdsk's own "Total" percentage counts for the numbered stages only.</summary>
        public bool TotalCounts => _phase.StartsWith("stage", StringComparison.Ordinal) || _phase is "" or "fatfiles";

        private TaskStep StageStep(int n, string chkdskName)
        {
            var name = chkdskName.Trim().TrimEnd('.', ' ');
            bool Says(string s) => name.Contains(s, StringComparison.OrdinalIgnoreCase);
            if (Says("basic file system structure"))
                return Make("stage1", "Checking every file's record",
                    "NTFS keeps a record for every file and folder in its Master File Table. Windows reads each record and checks it's whole and agrees with the rest. Drives with many small files take longest here.",
                    Estimate(MetadataTime(0.55)), n);
            if (Says("file name linkage"))
                return Make("stage2", "Checking folders and file names",
                    "Windows checks that every file is listed in the folder it belongs to, and that every folder entry points at a real file (the folder indexes).",
                    Estimate(MetadataTime(0.30)), n);
            if (Says("security descriptors"))
                return Make("stage3", "Checking permissions",
                    "Windows checks the security settings (who may open, change or delete what) stored for each file.",
                    Estimate(MetadataTime(0.15)), n);
            if (Says("bad clusters in user file data"))
                return Make("stage4", "Reading every file's data for bad sectors",
                    "Windows reads every part of the drive that holds your files and moves anything on an unreadable sector somewhere safe. This is the slow part of Look for Bad Sectors.",
                    Estimate(ReadTime(drive.Used)), n);
            if (Says("bad, free clusters") || Says("free clusters") || Says("free space"))
                return Make("stage5", "Reading free space for bad sectors",
                    "Windows reads every free part of the drive and marks any unreadable sector so it's never used.",
                    Estimate(ReadTime(Math.Max(0, drive.Size - drive.Used))), n);
            return Make("stage" + n, name.Length > 0 ? Sentence(name) : $"Stage {n}",
                "A step of Windows' file system check.", "", n);
        }

        private TaskStep UsnStep()
        {
            var (lo, hi) = drive.Kind is MediaKind.HardDrive or MediaKind.FlashDrive
                ? (TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(30))
                : (TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(10));
            return Make("usn", "Checking the change journal",
                "NTFS keeps a running list of recent changes to files (the USN journal) that Windows Search, backup and sync programs read. Windows checks every entry in it. "
                + "chkdsk gives no overall percentage for this part (that's why it used to sit at 99%), so the bar just moves. On a busy drive the journal holds millions of entries.",
                Estimate((lo, hi)), Stages + 1);
        }

        private TaskStep Make(string key, string what, string explain, string estimate, int step)
        {
            var prefix = step >= 1 && step <= Steps ? $"Step {step} of {Steps}: " : "";
            return new TaskStep("integrity.chkdsk." + (drive.Repair ? (drive.BadSectors ? "r." : "f.") : "scan.") + key,
                $"{prefix}{what} on {drive.Letter}:", explain, estimate, Scope(drive));
        }

        private string Estimate((TimeSpan Low, TimeSpan High) t) =>
            StepTime.Range(t.Low, t.High) + $" for this drive ({Basis(drive)})";

        /// <summary>The file system check proper scales with what's on the drive: per 100 GB used, by drive type.</summary>
        private (TimeSpan, TimeSpan) MetadataTime(double share)
        {
            var (lo, hi) = drive.Kind switch
            {
                MediaKind.NvmeSsd => (0.3, 2.0),
                MediaKind.Ssd => (0.5, 3.0),
                MediaKind.HardDrive => (3.0, 15.0),
                MediaKind.FlashDrive => (3.0, 20.0),
                _ => (1.0, 10.0),
            };
            double hundreds = Math.Max(0.2, drive.Used / 100e9);
            if (drive.Repair) { lo *= 1.3; hi *= 1.5; } // repairs also write
            return (TimeSpan.FromMinutes(Math.Max(0.1, lo * hundreds * share)), TimeSpan.FromMinutes(Math.Max(0.5, hi * hundreds * share)));
        }

        private (TimeSpan, TimeSpan) ReadTime(long bytes) => drive.Kind switch
        {
            MediaKind.NvmeSsd => StepTime.ForBytes(bytes, 800, 3000),
            MediaKind.Ssd => StepTime.ForBytes(bytes, 250, 500),
            MediaKind.HardDrive => StepTime.ForBytes(bytes, 60, 180),
            MediaKind.FlashDrive => StepTime.ForBytes(bytes, 10, 80),
            _ => StepTime.ForBytes(bytes, 60, 500),
        };
    }

    /// <summary>"C: NVMe SSD 500 GB": what a drive's times are kept under, so averages compare like with like.</summary>
    public static string Scope(ChkdskDrive d) => $"{d.Letter}: {MediaKindText.Name(d.Kind)} {StepTime.Size(d.Size)}";

    /// <summary>"476 GB NVMe SSD, 210 GB used".</summary>
    public static string Basis(ChkdskDrive d) => $"{StepTime.Size(d.Size)} {MediaKindText.Name(d.Kind)}, {StepTime.Size(d.Used)} used";

    /// <summary>How long reading or writing <paramref name="bytes"/> on a drive of this type usually takes.</summary>
    public static (TimeSpan Low, TimeSpan High) TransferTime(MediaKind kind, long bytes) => kind switch
    {
        MediaKind.NvmeSsd => StepTime.ForBytes(bytes, 800, 3000),
        MediaKind.Ssd => StepTime.ForBytes(bytes, 250, 500),
        MediaKind.HardDrive => StepTime.ForBytes(bytes, 60, 180),
        MediaKind.FlashDrive => StepTime.ForBytes(bytes, 10, 80),
        _ => StepTime.ForBytes(bytes, 30, 500),
    };

    /// <summary>One Drive Wiper pass or its read-back, as a step: what it does and how long it usually takes for this drive.</summary>
    public static TaskStep WipePass(string drive, MediaKind kind, long bytes, int pass, int passes, string passName, bool verifying, string scope)
    {
        var (lo, hi) = TransferTime(kind, bytes);
        var estimate = StepTime.Range(lo, hi) + $" for this drive ({StepTime.Size(bytes)} {MediaKindText.Name(kind)})";
        return verifying
            ? new TaskStep("wiper.verify", $"Checking the last pass on {drive}",
                "Reads the whole drive back and compares it with what the last pass wrote, so you know every part was really overwritten.", estimate, scope)
            : new TaskStep("wiper.pass", $"Pass {pass} of {passes} ({passName}) on {drive}",
                "Writes over every part of the drive, start to end. Each pass takes about as long as filling the whole drive once.", estimate, scope);
    }

    // ---------- sfc ----------

    /// <summary>Follows one sfc run (English messages only; other languages keep the card's own line).</summary>
    public sealed class SfcReader(bool repair, MediaKind windowsDrive)
    {
        private string _phase = "";
        private string Key(string k) => (repair ? "integrity.sfc.repair." : "integrity.sfc.") + k;

        public TaskStep First() => new(Key("start"), "Step 1 of 3: Starting Windows' System File Checker",
            "Windows starts its Modules Installer service, which sfc works through. If Windows Update is busy, sfc waits for it.",
            StepTime.Range(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2)));

        public Update? Read(string line)
        {
            var t = line.Trim();
            if (Has(t, "Beginning system scan") && _phase == "")
            {
                _phase = "prepare";
                return new Update(new TaskStep(Key("prepare"), "Step 1 of 3: Listing the protected files",
                    "sfc reads Windows' own record of every protected system file (tens of thousands of them) before checking them.",
                    Times(1, 3)), false, null);
            }
            if (Has(t, "Beginning verification phase") && _phase != "verify")
            {
                _phase = "verify";
                return new Update(new TaskStep(Key("verify"), "Step 2 of 3: " + (repair ? "Checking and repairing each protected file" : "Checking each protected file"),
                    "sfc compares each protected Windows file with the fingerprint Windows keeps for it"
                    + (repair ? " and puts back a clean copy from the component store when one doesn't match." : ". Nothing is changed."),
                    Times(repair ? 6 : 5, repair ? 25 : 20)), true, null);
            }
            if ((Has(t, "Verification 100% complete") || Has(t, "Windows Resource Protection")) && _phase != "finish")
            {
                _phase = "finish";
                return new Update(new TaskStep(Key("finish"), "Step 3 of 3: Writing the results",
                    "sfc writes what it found to Windows' CBS.log. Almost done.", StepTime.Range(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(30))), false, null);
            }
            return null;
        }

        private string Times(double lo, double hi)
        {
            double f = windowsDrive is MediaKind.HardDrive ? 3 : windowsDrive is MediaKind.NvmeSsd ? 0.7 : 1;
            return StepTime.Range(TimeSpan.FromMinutes(lo * f), TimeSpan.FromMinutes(hi * f)) + $" on this PC's Windows drive ({MediaKindText.Name(windowsDrive)})";
        }
    }

    // ---------- DISM ----------

    /// <summary>Follows one DISM run (it runs with /English, so its words are known). Its steps are told apart by its own percentage.</summary>
    public sealed class DismReader(bool repair, MediaKind windowsDrive)
    {
        private string _phase = "";
        private string Key(string k) => (repair ? "integrity.dism.repair." : "integrity.dism.") + k;

        public TaskStep First() => new(Key("start"), "Step 1 of 4: Starting Windows' DISM",
            "DISM opens the running Windows image and loads its servicing stack.",
            StepTime.Range(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(1)));

        public Update? Read(string line)
        {
            if (IntegrityCheck.PercentOf(line) is not { } p) return null;
            var phase = p < 20 ? "read" : p < 62 ? "check" : p < 84 ? "compare" : "finish";
            if (phase == _phase) return null;
            _phase = phase;
            return new Update(phase switch
            {
                "read" => new TaskStep(Key("read"), "Step 1 of 4: Reading the component store's records",
                    "DISM reads the list of every Windows component and the files that make it up.", Times(1, 4)),
                "check" => new TaskStep(Key("check"), "Step 2 of 4: Checking each component's files",
                    "DISM checks the clean copies Windows keeps of its own files (the component store in WinSxS) against their fingerprints.", Times(3, 12)),
                "compare" => new TaskStep(Key("compare"), repair ? "Step 3 of 4: Getting clean copies of damaged files" : "Step 3 of 4: Working out what's damaged",
                    repair
                        ? "DISM finds a clean copy of every damaged file, downloading it from Windows Update when it's needed. DISM often waits around 62% for several minutes here; that's normal."
                        : "DISM works out which components are damaged and whether they can be repaired. It often waits around 62% for several minutes here; that's normal.",
                    Times(repair ? 3 : 2, repair ? 20 : 8)),
                _ => new TaskStep(Key("finish"), repair ? "Step 4 of 4: Putting the clean copies back" : "Step 4 of 4: Finishing the check",
                    repair
                        ? "DISM replaces each damaged file and records the repair. It can wait around 85% for a while; that's normal."
                        : "DISM writes its result to Windows' DISM.log.",
                    Times(1, repair ? 8 : 3)),
            }, true, null);
        }

        private string Times(double lo, double hi)
        {
            double f = windowsDrive is MediaKind.HardDrive ? 2.5 : 1;
            return StepTime.Range(TimeSpan.FromMinutes(lo * f), TimeSpan.FromMinutes(hi * f));
        }
    }

    private static bool Has(string line, string text) => line.Contains(text, StringComparison.OrdinalIgnoreCase);

    private static string Sentence(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();

    [GeneratedRegex(@"^Stage\s+(\d)\s*:\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex StageRx();

    [GeneratedRegex(@"Stage:\s*(\d{1,3})\s*%", RegexOptions.IgnoreCase)]
    private static partial Regex StagePercentRx();
}
