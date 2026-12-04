using System.Security.Cryptography;

// Flight Tools owner's key tool (same scheme as Open Hangar's). Runs on the owner's PC, offline; private keys never
// go on the web server, into the repo, or into a chat.
//
//   dotnet run --project tools\KeyTool -- [folder]            Makes the RELEASE update signing key (ECDSA P-256).
//       update-signing-key.pem   PRIVATE. Paste into the GitHub secret UPDATE_SIGNING_KEY, keep a copy offline
//                                (USB stick / password manager), then delete it from the PC.
//       update-signing.pub       Public. Its line goes into app\FlightTools\Assets\update-signing.pub.
//
//   dotnet run --project tools\KeyTool -- --backup [folder]   Makes the BACKUP update signing key. The app trusts it
//                                                             too, so if the release key is lost or leaked, the backup
//                                                             key can still sign updates (and a new app can drop the old key).
//       update-signing-backup-key.pem  PRIVATE. OFFLINE only; never GitHub unless the release key is lost.
//       update-signing-backup.pub      Public. Its line goes into app\FlightTools\Assets\update-signing.pub too.
try
{
    var backup = args.Contains("--backup");
    var unknown = args.FirstOrDefault(a => a.StartsWith("--") && a != "--backup");
    if (unknown != null)
    {
        Console.Error.WriteLine("Usage: FlightTools-KeyTool [--backup] [folder]");
        return 2;
    }
    var folder = args.FirstOrDefault(a => !a.StartsWith("--")) ?? Directory.GetCurrentDirectory();

    var privatePath = Path.Combine(folder, backup ? "update-signing-backup-key.pem" : "update-signing-key.pem");
    var publicPath = Path.Combine(folder, backup ? "update-signing-backup.pub" : "update-signing.pub");
    if (File.Exists(privatePath))
    {
        Console.Error.WriteLine($"{privatePath} already exists. Not overwriting a key.");
        return 1;
    }

    using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    File.WriteAllText(privatePath, key.ExportPkcs8PrivateKeyPem() + "\n");
    var publicKey = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
    File.WriteAllText(publicPath, publicKey + "\n");

    Console.WriteLine(backup ? "Made the BACKUP update signing key." : "Made the RELEASE update signing key.");
    Console.WriteLine(backup
        ? $"PRIVATE (keep OFFLINE: USB stick and password manager; NOT GitHub): {privatePath}"
        : $"PRIVATE (GitHub secret UPDATE_SIGNING_KEY, keep a copy offline, then delete from this PC): {privatePath}");
    Console.WriteLine($"Public (safe to share; goes into the app): {publicKey}");
    return 0;
}
catch (Exception e) when (e is IOException or CryptographicException or UnauthorizedAccessException or ArgumentException)
{
    Console.Error.WriteLine($"Failed: {e.Message}");
    return 1;
}
