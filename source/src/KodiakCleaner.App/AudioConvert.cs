using KodiakCleaner.Core.Tools.Archives;
using NAudio.MediaFoundation;
using NAudio.Wave;

namespace KodiakCleaner.App;

/// <summary>The audio formats the Audio CD tools write, A to Z.</summary>
public enum AudioFormat { Aac, Mp3, Wav, Wma }

/// <summary>
/// Audio conversion with Windows' own Media Foundation codecs (through NAudio, MIT): reads MP3, AAC/M4A, WMA, WAV and FLAC
/// (where Windows has the codec) and writes MP3, AAC (.m4a), WMA or WAV. Nothing is downloaded or installed; a format Windows
/// has no encoder for (some N editions) says so.
/// </summary>
public static class AudioConvert
{
    public static string Extension(AudioFormat f) => f switch { AudioFormat.Aac => "m4a", AudioFormat.Mp3 => "mp3", AudioFormat.Wma => "wma", _ => "wav" };
    public static string Name(AudioFormat f) => f switch { AudioFormat.Aac => "AAC (M4A)", AudioFormat.Mp3 => "MP3", AudioFormat.Wma => "WMA", _ => "WAV" };

    public const string OpenFilter = "Audio Files (*.mp3, *.m4a, *.aac, *.wma, *.wav, *.flac)|*.mp3;*.m4a;*.aac;*.wma;*.wav;*.flac|All Files (*.*)|*.*";

    private static bool _started;

    private static void Start()
    {
        if (_started) return;
        MediaFoundationApi.Startup();
        _started = true;
    }

    /// <summary>Converts one file. <paramref name="kbps"/> is used for MP3, AAC and WMA.</summary>
    public static void Convert(string source, string target, AudioFormat format, int kbps, CancellationToken ct)
    {
        Start();
        var part = target + ".kodiak-part";
        try
        {
            using (var reader = new MediaFoundationReader(source))
            {
                ct.ThrowIfCancellationRequested();
                switch (format)
                {
                    case AudioFormat.Wav:
                        WaveFileWriter.CreateWaveFile(part, reader);
                        break;
                    case AudioFormat.Mp3:
                        MediaFoundationEncoder.EncodeToMp3(reader, part, kbps * 1000);
                        break;
                    case AudioFormat.Aac:
                        MediaFoundationEncoder.EncodeToAac(reader, part, kbps * 1000);
                        break;
                    case AudioFormat.Wma:
                        MediaFoundationEncoder.EncodeToWma(reader, part, kbps * 1000);
                        break;
                }
            }
            File.Move(part, target, true);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException)
        {
            TryDelete(part);
            throw new ArchiveException($"Windows couldn't convert '{Path.GetFileName(source)}' to {Name(format)}: {ex.Message}", ex);
        }
        catch { TryDelete(part); throw; }
    }

    /// <summary>Any audio file as CD audio (44.1 kHz, 16-bit, stereo WAV), for burning an audio CD.</summary>
    public static void ToCdWav(string source, string target, CancellationToken ct)
    {
        Start();
        var part = target + ".kodiak-part";
        try
        {
            using (var reader = new MediaFoundationReader(source))
            using (var resampler = new MediaFoundationResampler(reader, new WaveFormat(44100, 16, 2)) { ResamplerQuality = 60 })
            {
                ct.ThrowIfCancellationRequested();
                WaveFileWriter.CreateWaveFile(part, resampler);
            }
            File.Move(part, target, true);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException or ArgumentException)
        {
            TryDelete(part);
            throw new ArchiveException($"Windows couldn't read '{Path.GetFileName(source)}' as audio: {ex.Message}", ex);
        }
        catch { TryDelete(part); throw; }
    }

    /// <summary>How long a file plays, or null when Windows can't read it.</summary>
    public static TimeSpan? Length(string path)
    {
        try
        {
            Start();
            using var reader = new MediaFoundationReader(path);
            return reader.TotalTime;
        }
        catch (Exception) { return null; }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
