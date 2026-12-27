using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ellipse = System.Windows.Shapes.Ellipse;
using System.Windows.Threading;
using System.Windows.Markup;

[assembly: AssemblyTitle("Codex Launcher")]
[assembly: AssemblyDescription("Unofficial Windows desktop profile launcher")]
[assembly: AssemblyProduct("Codex Launcher")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

internal sealed class PackageInfo
{
    internal string Family, AppId, Exe, Version;
    internal string Aumid { get { return Family + "!" + AppId; } }
}

internal static class Profiles
{
    internal static string Root { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexLauncher"); } }
    internal static string Secondary { get { return Path.Combine(Root, "Secondary"); } }
    internal static string CodexHome { get { return Path.Combine(Secondary, "codex-home"); } }
    internal static string UserData { get { return Path.Combine(Secondary, "user-data"); } }

    internal static void Initialize()
    {
        foreach (string path in new[] { Root, Secondary, CodexHome, UserData })
        {
            Directory.CreateDirectory(path);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Profile directory is a junction or symbolic link: " + path);
        }
    }
}

internal static class PackageLauncher
{
    // Appx is a built-in Windows module. Invoke typed cmdlets through the
    // Windows PowerShell API, not a script, shell command, or policy override.
    private static Runspace OpenAppx()
    {
        Runspace runspace = RunspaceFactory.CreateRunspace();
        try
        {
            runspace.Open();
            using (PowerShell ps = PowerShell.Create())
            {
                ps.Runspace = runspace;
                ps.AddCommand("Import-Module").AddParameter("Name", "Appx").AddParameter("ErrorAction", "Stop");
                Invoke(ps);
            }
            return runspace;
        }
        catch { runspace.Dispose(); throw; }
    }

    private static Collection<PSObject> Invoke(PowerShell ps)
    {
        Collection<PSObject> values = ps.Invoke();
        if (ps.HadErrors)
            throw new InvalidOperationException(String.Join("; ", ps.Streams.Error.Select(e => e.ToString())));
        return values;
    }

    private static string Property(PSObject value, string name)
    {
        PSPropertyInfo p = value.Properties[name];
        return p == null || p.Value == null ? "" : p.Value.ToString();
    }

    private static Version ParseVersion(string value)
    {
        Version version;
        return Version.TryParse(value, out version) ? version : new Version(0, 0);
    }

    private static XmlElement AppEntry(XmlDocument manifest)
    {
        XmlNodeList nodes = manifest.SelectNodes("//*[local-name()='Applications']/*[local-name()='Application']");
        XmlElement first = null;
        foreach (XmlElement node in nodes)
        {
            string id = node.GetAttribute("Id");
            string exe = node.GetAttribute("Executable");
            if (id == "App" && exe.Length > 0) return node;
            if (first == null && IsExpectedExe(exe)) first = node;
        }
        if (first == null) throw new InvalidOperationException("The app manifest has an unfamiliar entry point.");
        return first;
    }

    private static bool IsExpectedExe(string path)
    {
        string file = Path.GetFileName(path);
        return String.Equals(file, "ChatGPT.exe", StringComparison.OrdinalIgnoreCase) ||
               String.Equals(file, "Codex.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveExe(string installLocation, XmlElement entry)
    {
        string root = Path.GetFullPath(installLocation).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string path = Path.GetFullPath(Path.Combine(root, entry.GetAttribute("Executable")));
        if (!IsExpectedExe(path)) path = Path.Combine(root, "app", "ChatGPT.exe");
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !IsExpectedExe(path) || !File.Exists(path))
            throw new InvalidOperationException("The installed app executable could not be found safely.");
        return path;
    }

    internal static PackageInfo Detect()
    {
        using (Runspace rs = OpenAppx())
        {
            PSObject package;
            using (PowerShell ps = PowerShell.Create())
            {
                ps.Runspace = rs;
                ps.AddCommand("Get-AppxPackage").AddParameter("Name", "OpenAI.Codex").AddParameter("ErrorAction", "Stop");
                package = Invoke(ps).OrderByDescending(p => ParseVersion(Property(p, "Version"))).FirstOrDefault();
            }
            if (package == null) throw new InvalidOperationException("The official OpenAI.Codex Windows app is not installed for this user.");
            XmlDocument manifest;
            using (PowerShell ps = PowerShell.Create())
            {
                ps.Runspace = rs;
                ps.AddCommand("Get-AppxPackageManifest").AddParameter("Package", Property(package, "PackageFullName")).AddParameter("ErrorAction", "Stop");
                PSObject item = Invoke(ps).FirstOrDefault();
                manifest = item == null ? null : item.BaseObject as XmlDocument;
                if (manifest == null) throw new InvalidOperationException("Windows returned an unfamiliar package manifest.");
            }
            XmlElement entry = AppEntry(manifest);
            return new PackageInfo {
                Family = Property(package, "PackageFamilyName"),
                AppId = entry.GetAttribute("Id"),
                Exe = ResolveExe(Property(package, "InstallLocation"), entry),
                Version = Property(package, "Version")
            };
        }
    }

    internal static void LaunchMain(PackageInfo info)
    {
        Process.Start(new ProcessStartInfo {
            FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            Arguments = "shell:AppsFolder\\" + info.Aumid,
            UseShellExecute = false
        });
    }

    internal static void LaunchSecondary(PackageInfo info)
    {
        Profiles.Initialize();
        using (Runspace rs = OpenAppx())
        using (PowerShell ps = PowerShell.Create())
        {
            ps.Runspace = rs;
            ps.AddCommand("Invoke-CommandInDesktopPackage")
              .AddParameter("PackageFamilyName", info.Family)
              .AddParameter("AppId", info.AppId)
              .AddParameter("Command", Assembly.GetExecutingAssembly().Location)
              .AddParameter("Args", "--profile-child")
              .AddParameter("PreventBreakaway", true)
              .AddParameter("ErrorAction", "Stop");
            Invoke(ps);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint length, StringBuilder value);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackagePath(ref uint length, StringBuilder value);

    private delegate int PackageQuery(ref uint length, StringBuilder value);
    private static string QueryPackage(PackageQuery query)
    {
        uint length = 0;
        int result = query(ref length, null);
        if (result != 122 || length == 0 || length > 32768)
            throw new InvalidOperationException("The secondary launcher is not running in the expected Windows package context.");
        StringBuilder buffer = new StringBuilder((int)length);
        result = query(ref length, buffer);
        if (result != 0) throw new InvalidOperationException("Windows could not resolve the package context: " + result);
        return buffer.ToString();
    }

    // This mode is only called through the documented Windows Appx command.
    // Refuse to start anything unless this process has the expected package
    // identity. There are no arbitrary command-line or executable arguments.
    internal static void LaunchInPackage()
    {
        string fullName = QueryPackage(GetCurrentPackageFullName);
        if (!fullName.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected package identity; secondary launch stopped.");
        string install = QueryPackage(GetCurrentPackagePath);
        XmlDocument manifest = new XmlDocument { XmlResolver = null };
        manifest.Load(Path.Combine(install, "AppxManifest.xml"));
        string exe = ResolveExe(install, AppEntry(manifest));
        Profiles.Initialize();
        ProcessStartInfo start = new ProcessStartInfo {
            FileName = exe,
            Arguments = "--user-data-dir=\"" + Profiles.UserData + "\"",
            UseShellExecute = false
        };
        start.EnvironmentVariables["CODEX_HOME"] = Profiles.CodexHome;
        Process.Start(start);
    }
}

internal sealed class LauncherWindow
{
    private Window window;
    private TextBlock status, packageStatus;
    private Ellipse dot;
    private Button main, second, both, refresh, folder;
    private PackageInfo info;
    private DispatcherTimer timer;

    private T Find<T>(string name) where T : class
    {
        T element = window.FindName(name) as T;
        if (element == null) throw new InvalidOperationException("Missing UI element: " + name);
        return element;
    }
    private static SolidColorBrush Brush(string hex)
    {
        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
    }

    internal LauncherWindow()
    {
        Assembly assembly = Assembly.GetExecutingAssembly();
        using (Stream xaml = assembly.GetManifestResourceStream("CodexLauncher.UI"))
        {
            if (xaml == null) throw new InvalidOperationException("Missing UI resource.");
            window = (Window)XamlReader.Load(xaml);
        }
        using (Stream icon = assembly.GetManifestResourceStream("CodexLauncher.Icon"))
        {
            if (icon == null) throw new InvalidOperationException("Missing icon resource.");
            window.Icon = BitmapFrame.Create(icon, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        }
        status = Find<TextBlock>("Status"); packageStatus = Find<TextBlock>("PackageStatus"); dot = Find<Ellipse>("PackageDot");
        main = Find<Button>("MainButton"); second = Find<Button>("SecondButton"); both = Find<Button>("BothButton");
        refresh = Find<Button>("RefreshButton"); folder = Find<Button>("FolderButton");
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += delegate { timer.Stop(); Request(true); };
        main.Click += delegate { Request(false); };
        second.Click += delegate { Request(true); };
        both.Click += delegate { LaunchBoth(); };
        refresh.Click += delegate { Detect(); };
        folder.Click += delegate {
            try {
                Profiles.Initialize();
                Process.Start(new ProcessStartInfo { FileName = Profiles.Secondary, UseShellExecute = true });
            } catch (Exception ex) { SetStatus(ex.Message, true); }
        };
        window.Closed += delegate { timer.Stop(); };
    }

    private void SetStatus(string message, bool error = false)
    {
        status.Text = message;
        status.Foreground = Brush(error ? "#FCA5A5" : "#ADB5C3");
    }

    private void EnableLaunch(bool enabled)
    {
        main.IsEnabled = second.IsEnabled = both.IsEnabled = enabled;
        refresh.IsEnabled = true;
    }

    private void Detect()
    {
        EnableLaunch(false);
        try {
            info = PackageLauncher.Detect();
            packageStatus.Text = "Codex installed  |  " + info.Version;
            dot.Fill = Brush("#80D7AF");
            EnableLaunch(true);
            SetStatus("Ready. For the first isolated launch, open the second account by itself and verify the separate sign-in.");
        } catch (Exception ex) {
            info = null;
            packageStatus.Text = "Desktop app unavailable";
            dot.Fill = Brush("#FCA5A5");
            SetStatus(ex.Message, true);
        }
    }

    private void Request(bool isolated)
    {
        EnableLaunch(false); refresh.IsEnabled = false;
        try {
            info = PackageLauncher.Detect();
            if (isolated) {
                PackageLauncher.LaunchSecondary(info);
                SetStatus("Second account launch requested. Verify that a separate window appears; do not sign out of the main account.");
            } else {
                PackageLauncher.LaunchMain(info);
                SetStatus("Main account launch requested. Check the Codex window.");
            }
        } catch (Exception ex) { SetStatus("Launch failed: " + ex.Message, true); }
        finally { EnableLaunch(info != null); }
    }

    private void LaunchBoth()
    {
        EnableLaunch(false); refresh.IsEnabled = false;
        try {
            info = PackageLauncher.Detect();
            PackageLauncher.LaunchMain(info);
            SetStatus("Main account requested. Starting the isolated instance in 3 seconds...");
            timer.Start();
        } catch (Exception ex) {
            SetStatus("Launch failed: " + ex.Message, true);
            EnableLaunch(info != null);
        }
    }

    internal void Show()
    {
        Detect();
        window.ShowDialog();
    }
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool validate = args.Length == 1 && args[0] == "--validate-ui";
        try {
            if (args.Length == 1 && args[0] == "--profile-child") {
                PackageLauncher.LaunchInPackage();
                return 0;
            }
            if (args.Length != 0 && !validate)
                throw new InvalidOperationException("Unknown launcher argument.");
            LauncherWindow launcher = new LauncherWindow();
            if (!validate) launcher.Show();
            return 0;
        } catch (Exception ex) {
            if (!validate) MessageBox.Show(ex.Message, "Codex Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
