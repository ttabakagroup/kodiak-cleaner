using System.Diagnostics;
using System.Security.Cryptography;

// Make Update Key (2026-12-10): the same key tools/SupporterCodes make-update-key makes, in one double-click for Ted.
// It saves update-private.pem and update-public.pem in a "Kodiak Cleaner Update Key" folder beside itself, copies the private
// key to the clipboard, opens the GitHub page for adding the UPDATE_SIGNING_KEY secret and says what to do next.
// It never sends anything anywhere and refuses to make a second key (that would stop installed copies taking updates).

const string SecretPage = "https://github.com/ttabakagroup/kodiak-cleaner/settings/secrets/actions/new";
var folder = Path.Combine(AppContext.BaseDirectory, "Kodiak Cleaner Update Key");
var privatePath = Path.Combine(folder, "update-private.pem");
var publicPath = Path.Combine(folder, "update-public.pem");

Console.Title = "Make the Kodiak Cleaner Update Key";
Console.WriteLine("Kodiak Cleaner update key\n");
string privatePem;
if (File.Exists(privatePath) && File.Exists(publicPath))
{
    Console.WriteLine("The key already exists, so no new one was made (a new key would stop installed copies taking updates).");
    privatePem = File.ReadAllText(privatePath);
}
else if (File.Exists(privatePath) || File.Exists(publicPath))
{
    Console.WriteLine($"Only half of the key is in {folder}. Nothing was changed. Ask Claude what to do.");
    Pause(); return 1;
}
else
{
    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    Directory.CreateDirectory(folder);
    privatePem = key.ExportPkcs8PrivateKeyPem();
    File.WriteAllText(privatePath, privatePem);
    File.WriteAllText(publicPath, key.ExportSubjectPublicKeyInfoPem());
    Console.WriteLine($"Made the key in:\n  {folder}\n");
}

var copied = Copy(privatePem);
Console.WriteLine(copied
    ? "The private key is copied. GitHub's New secret page is opening in your browser:"
    : "Couldn't copy the private key. Open update-private.pem in Notepad and copy all of it. Then on GitHub's New secret page:");
Console.WriteLine("  1. Name: UPDATE_SIGNING_KEY");
Console.WriteLine("  2. Secret: click the box and press Ctrl+V");
Console.WriteLine("  3. Click Add secret");
Console.WriteLine("\nThen tell Claude \"key added\". Claude reads only update-public.pem from this folder.");
Console.WriteLine("Keep a backup of update-private.pem somewhere safe (a USB drive or password manager). Never send it to anyone.");
try { Process.Start(new ProcessStartInfo(SecretPage) { UseShellExecute = true }); } catch (Exception) { Console.WriteLine($"\nOpen {SecretPage}"); }
Pause();
return 0;

static bool Copy(string text)
{
    try
    {
        using var clip = Process.Start(new ProcessStartInfo("clip.exe") { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true })!;
        clip.StandardInput.Write(text);
        clip.StandardInput.Close();
        return clip.WaitForExit(5000) && clip.ExitCode == 0;
    }
    catch (Exception) { return false; }
}

static void Pause()
{
    Console.WriteLine("\nPress any key to close.");
    try { Console.ReadKey(true); } catch (InvalidOperationException) { }
}
