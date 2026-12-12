using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class UpdateRequest
{
    public int parentPid;
    public string installRoot, packagePath, payload, signature;
}
internal sealed class InstalledFiles { public int build; public string[] files; }

internal static class NeotoUpdater
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
    [STAThread]
    private static int Main(string[] args)
    {
        bool noUi = args.Length > 0 && args[0] == "--no-ui";
        if (noUi) args = args.Skip(1).ToArray();
        try
        {
            if (args.Length == 3 && args[0] == "--verify")
            {
                var signed = Json.Deserialize<NeotoSignedRelease>(File.ReadAllText(args[1]));
                var release = VerifyRelease(signed);
                ValidateArchive(args[2], release);
                Console.WriteLine("PASS: signature, package hash, managed-file list and archive paths.");
                return 0;
            }
            if (args.Length != 1) throw new InvalidDataException("Missing update request.");
            string requestPath = Path.GetFullPath(args[0]);
            string runnerRoot = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
            if (!requestPath.Equals(Path.Combine(runnerRoot, "request.json"), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid update request location.");
            var request = Json.Deserialize<UpdateRequest>(File.ReadAllText(requestPath));
            var envelope = new NeotoSignedRelease { schemaVersion = 1, payload = request.payload, signature = request.signature };
            NeotoRelease target = VerifyRelease(envelope);
            string root = Path.GetFullPath(request.installRoot).TrimEnd(Path.DirectorySeparatorChar);
            if (root.Equals(Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid installation folder.");
            string exe = NeotoReleaseSecurity.ContainedPath(root, "Neoto.exe");
            string updateRoot = Directory.GetParent(runnerRoot).FullName;
            string package = Path.GetFullPath(request.packagePath);
            if (!package.StartsWith(updateRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
                throw new InvalidDataException("Invalid package or game location.");
            InstalledFiles old = ReadInstalled(root);
            if (target.build <= old.build) throw new InvalidDataException("The update is not newer than the installed game.");
            ValidateArchive(package, target);
            Process parent = null;
            try
            {
                parent = Process.GetProcessById(request.parentPid);
                if (!parent.MainModule.FileName.Equals(exe, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The update request did not come from this game.");
            }
            catch (ArgumentException) { } // The game has already exited normally.
            if (parent != null && !parent.WaitForExit(60000)) throw new IOException("Neoto must close before it can be updated.");
            // Keep promotion/rollback on the installation volume, even when the download cache is on another drive.
            string stage = Path.Combine(root, ".neoto-staging-" + Guid.NewGuid().ToString("N"));
            string backup = Path.Combine(root, ".neoto-backup-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage); Directory.CreateDirectory(backup);
            InstalledFiles incoming = Extract(package, stage, target);
            Apply(root, stage, backup, old, incoming);
            Process.Start(new ProcessStartInfo { FileName = exe, WorkingDirectory = root, UseShellExecute = true });
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            if (!noUi && !(args.Length > 0 && args[0] == "--verify"))
                MessageBox.Show("Neoto could not finish its update. Your previous game files were preserved.\n\n" + error.Message,
                    "Neoto Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
    }
    private static NeotoRelease VerifyRelease(NeotoSignedRelease signed)
    {
        var manifest = Json.Deserialize<NeotoReleaseManifest>(NeotoReleaseSecurity.Verify(signed, NeotoUpdaterKey.Modulus, NeotoUpdaterKey.Exponent));
        if (manifest.schemaVersion != 2 || !NeotoReleaseSecurity.IsValidPackage(manifest.windows, "windows"))
            throw new InvalidDataException("Invalid signed Windows release.");
        return manifest.windows;
    }
    private static InstalledFiles ReadInstalled(string root)
    {
        string path = NeotoReleaseSecurity.ContainedPath(root, "neoto-files.json");
        if (!File.Exists(path)) throw new InvalidDataException("This installation does not have its update file list.");
        var list = Json.Deserialize<InstalledFiles>(File.ReadAllText(path));
        ValidateList(list, root);
        return list;
    }
    private static void ValidateList(InstalledFiles list, string root)
    {
        if (list == null || list.build < 1 || list.files == null || list.files.Length < 3 || list.files.Length > 100000)
            throw new InvalidDataException("Invalid managed file list.");
        var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in list.files)
        {
            NeotoReleaseSecurity.ContainedPath(root, file);
            if (!ManagedPath(file)) throw new InvalidDataException("The update includes a path outside Neoto's managed game files.");
            if (!unique.Add(file.Replace('\\', '/'))) throw new InvalidDataException("Duplicate managed file path.");
        }
        if (!unique.Contains("Neoto.exe") || !unique.Contains("UnityPlayer.dll") || !unique.Contains("neoto-files.json"))
            throw new InvalidDataException("Missing core game files.");
    }
    private static bool ManagedPath(string path)
    {
        path = path.Replace('\\', '/');
        string[] roots = { "Neoto.exe", "UnityPlayer.dll", "UnityCrashHandler64.exe", "GameAssembly.dll", "baselib.dll", "WinPixEventRuntime.dll", "neoto-files.json", "neoto-build.json" };
        return roots.Contains(path, StringComparer.OrdinalIgnoreCase) || path.StartsWith("Neoto_Data/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("MonoBleedingEdge/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("D3D12/", StringComparison.OrdinalIgnoreCase);
    }
    private static InstalledFiles ValidateArchive(string package, NeotoRelease release)
    {
        if (!NeotoReleaseSecurity.VerifyFile(package, release)) throw new InvalidDataException("The update package did not verify.");
        string fakeRoot = Path.Combine(Path.GetTempPath(), "NeotoArchiveValidation");
        using (ZipArchive zip = ZipFile.OpenRead(package))
        {
            if (zip.Entries.Count > 100000) throw new InvalidDataException("Too many package entries.");
            long expanded = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in zip.Entries)
            {
                NeotoReleaseSecurity.ContainedPath(fakeRoot, entry.FullName);
                if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new InvalidDataException("Links are not allowed in updates.");
                if (entry.FullName.EndsWith("/")) continue;
                if (!names.Add(entry.FullName.Replace('\\', '/'))) throw new InvalidDataException("Duplicate package entry.");
                expanded = checked(expanded + entry.Length);
                if (expanded > 20L * 1024 * 1024 * 1024) throw new InvalidDataException("Expanded update is too large.");
            }
            var manifestEntry = zip.GetEntry("neoto-files.json");
            if (manifestEntry == null || manifestEntry.Length > 4 * 1024 * 1024) throw new InvalidDataException("Missing package file list.");
            InstalledFiles list;
            using (var reader = new StreamReader(manifestEntry.Open())) list = Json.Deserialize<InstalledFiles>(reader.ReadToEnd());
            ValidateList(list, fakeRoot);
            if (list.build != release.build || !names.SetEquals(list.files.Select(p => p.Replace('\\', '/'))))
                throw new InvalidDataException("Package contents do not match their release file list.");
            return list;
        }
    }
    private static InstalledFiles Extract(string package, string destination, NeotoRelease release)
    {
        InstalledFiles list = ValidateArchive(package, release);
        using (ZipArchive zip = ZipFile.OpenRead(package))
            foreach (var entry in zip.Entries)
            {
                if (entry.FullName.EndsWith("/")) continue;
                string target = NeotoReleaseSecurity.ContainedPath(destination, entry.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                entry.ExtractToFile(target, false);
            }
        return list;
    }
    private static void Apply(string root, string stage, string backup, InstalledFiles old, InstalledFiles incoming)
    {
        var owned = new HashSet<string>(old.files.Select(p => p.Replace('\\', '/')), StringComparer.OrdinalIgnoreCase);
        foreach (string relative in incoming.files)
        {
            string target = NeotoReleaseSecurity.ContainedPath(root, relative);
            if (File.Exists(target) && !owned.Contains(relative.Replace('\\', '/')))
                throw new IOException("An unrelated file uses an update path. No files were changed.");
            CheckParents(root, target);
        }
        var moved = new List<string>(); var installed = new List<string>();
        try
        {
            foreach (string relative in old.files)
            {
                string source = NeotoReleaseSecurity.ContainedPath(root, relative);
                CheckParents(root, source);
                if (!File.Exists(source)) continue;
                string target = NeotoReleaseSecurity.ContainedPath(backup, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Move(source, target); moved.Add(relative);
            }
            // Promote the executable last, after the rest of its matching version is ready.
            foreach (string relative in incoming.files.OrderBy(p => p.Equals("Neoto.exe", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
            {
                string source = NeotoReleaseSecurity.ContainedPath(stage, relative);
                string target = NeotoReleaseSecurity.ContainedPath(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)); File.Move(source, target); installed.Add(relative);
            }
        }
        catch
        {
            foreach (string relative in installed)
            {
                string path = NeotoReleaseSecurity.ContainedPath(root, relative);
                if (File.Exists(path)) File.Delete(path);
            }
            foreach (string relative in moved)
            {
                string source = NeotoReleaseSecurity.ContainedPath(backup, relative);
                string target = NeotoReleaseSecurity.ContainedPath(root, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                if (File.Exists(source)) File.Move(source, target);
            }
            throw;
        }
    }
    private static void CheckParents(string root, string path)
    {
        string current = path;
        while (!current.Equals(root, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Linked update paths are not supported.");
            current = Path.GetDirectoryName(current);
        }
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked installation folders are not supported.");
    }
}
