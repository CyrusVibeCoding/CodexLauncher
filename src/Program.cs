using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex Launcher")]
[assembly: AssemblyDescription("Unofficial Windows launcher for separate Codex desktop profiles")]
[assembly: AssemblyProduct("Codex Launcher")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        string work = null;
        try
        {
            // The original, user-tested PowerShell UI is embedded as a resource.
            // No script or other runtime is fetched from the internet.
            work = Path.Combine(Path.GetTempPath(), "CodexLauncher-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            string script = Path.Combine(work, "CodexLauncher.ps1");
            using (Stream embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("CodexLauncher.Script"))
            {
                if (embedded == null)
                    throw new InvalidOperationException("The launcher resource is missing.");
                using (FileStream output = new FileStream(script, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    embedded.CopyTo(output);
            }

            string icon = Path.Combine(work, "CodexLauncher.ico");
            using (Stream embeddedIcon = Assembly.GetExecutingAssembly().GetManifestResourceStream("CodexLauncher.Icon"))
            {
                if (embeddedIcon != null)
                    using (FileStream output = new FileStream(icon, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        embeddedIcon.CopyTo(output);
            }

            string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell", "v1.0", "powershell.exe");
            if (!File.Exists(powershell))
                throw new FileNotFoundException("Windows PowerShell is not available.", powershell);

            // Match Launch.cmd: a process-scoped setting, never a policy change.
            ProcessStartInfo options = new ProcessStartInfo
            {
                FileName = powershell,
                Arguments = "-NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass -File \"" + script + "\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = work
            };
            using (Process child = Process.Start(options))
            {
                if (child == null)
                    throw new InvalidOperationException("Windows could not start the launcher.");
                child.WaitForExit();
                if (child.ExitCode != 0)
                    throw new InvalidOperationException("The launcher exited with code " + child.ExitCode + ". Check your Windows script policy and installation.");
            }
            return 0;
        }
        catch (Exception error)
        {
            MessageBox.Show(error.Message, "Codex Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        finally
        {
            // Only delete the unique temporary script directory created by this process.
            // The persistent secondary profile is stored elsewhere and is never removed.
            if (work != null)
            {
                try { File.Delete(Path.Combine(work, "CodexLauncher.ps1")); File.Delete(Path.Combine(work, "CodexLauncher.ico")); Directory.Delete(work); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
