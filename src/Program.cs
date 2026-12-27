using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Threading;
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
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]

internal sealed class PackageInfo
{
    internal string Family, AppId, Exe, Version;
    internal string Aumid { get { return Family + "!" + AppId; } }
}

public sealed class AccountProfile
{
    internal AccountProfile(string id, string name) { Id = id; Name = name; }
    public string Id { get; private set; }
    public string Name { get; internal set; }
    public bool IsMain { get { return Id == "main"; } }
    public string Subtitle { get { return IsMain ? "Your existing Codex session" : "Separate sign-in and local data"; } }
}

internal static class Profiles
{
    internal static string Root { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexLauncher"); } }
    internal static string Settings { get { return Path.Combine(Root, "profiles.xml"); } }

    internal static bool IsId(string id)
    {
        Guid value;
        return id == "main" || id == "secondary" ||
            (id != null && Guid.TryParseExact(id, "N", out value) && value.ToString("N") == id);
    }

    internal static string DataRoot(string id)
    {
        if (!IsId(id) || id == "main") throw new InvalidOperationException("Invalid isolated profile.");
        if (id == "secondary") return Path.Combine(Root, "Secondary");
        return Path.Combine(Root, "Profiles", id);
    }
    internal static string CodexHome(string id) { return Path.Combine(DataRoot(id), "codex-home"); }
    internal static string UserData(string id) { return Path.Combine(DataRoot(id), "user-data"); }

    internal static void EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        RejectLink(path);
    }

    internal static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Profile path is a junction or symbolic link: " + path);
    }

    internal static void Initialize(string id)
    {
        string folder = DataRoot(id);
        EnsureDirectory(Root);
        if (id != "secondary") EnsureDirectory(Path.Combine(Root, "Profiles"));
        foreach (string path in new[] { folder, CodexHome(id), UserData(id) }) EnsureDirectory(path);
    }
}

internal static class ProfileStore
{
    private static ObservableCollection<AccountProfile> Defaults()
    {
        return new ObservableCollection<AccountProfile> {
            new AccountProfile("main", "Main account"), new AccountProfile("secondary", "Second account")
        };
    }

    internal static string ValidateName(string name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0 || name.Length > 40) throw new InvalidOperationException("Enter a name between 1 and 40 characters.");
        XmlConvert.VerifyXmlChars(name);
        return name;
    }

    private static void Validate(IEnumerable<AccountProfile> profiles)
    {
        var list = profiles.ToList();
        if (list.Count(p => p.Id == "main") != 1 || list.Count(p => p.Id == "secondary") != 1 ||
            list.Any(p => !Profiles.IsId(p.Id)) || list.Select(p => p.Id).Distinct().Count() != list.Count)
            throw new InvalidOperationException("The saved profile IDs are invalid. No accounts were changed.");
        foreach (AccountProfile profile in list) ValidateName(profile.Name);
        if (list.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count)
            throw new InvalidOperationException("Account names must be unique.");
    }

    internal static ObservableCollection<AccountProfile> Load()
    {
        if (Directory.Exists(Profiles.Root)) Profiles.RejectLink(Profiles.Root);
        return LoadFile(Profiles.Settings);
    }

    private static ObservableCollection<AccountProfile> LoadFile(string file)
    {
        if (!File.Exists(file)) return Defaults();
        Profiles.RejectLink(file);
        XmlDocument document = new XmlDocument { XmlResolver = null };
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1048576 };
        using (XmlReader reader = XmlReader.Create(file, settings)) document.Load(reader);
        if (document.DocumentElement == null || document.DocumentElement.Name != "profiles")
            throw new InvalidOperationException("The profile settings file is invalid.");
        var records = new ObservableCollection<AccountProfile>();
        foreach (XmlElement item in document.DocumentElement.SelectNodes("profile"))
            records.Add(new AccountProfile(item.GetAttribute("id"), ValidateName(item.GetAttribute("name"))));
        Validate(records);
        return records;
    }

    internal static void Save(IEnumerable<AccountProfile> profiles)
    {
        Profiles.EnsureDirectory(Profiles.Root);
        SaveFile(Profiles.Settings, profiles);
    }

    private static void SaveFile(string file, IEnumerable<AccountProfile> profiles)
    {
        Validate(profiles);
        if (File.Exists(file)) Profiles.RejectLink(file);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var writer = XmlWriter.Create(temp, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) }))
            {
                writer.WriteStartElement("profiles");
                foreach (AccountProfile profile in profiles)
                {
                    writer.WriteStartElement("profile");
                    writer.WriteAttributeString("id", profile.Id);
                    writer.WriteAttributeString("name", profile.Name);
                    writer.WriteEndElement();
                }
                writer.WriteEndElement();
            }
            if (File.Exists(file)) File.Replace(temp, file, null);
            else File.Move(temp, file);
        } finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static void ValidateRoundTrip()
    {
        string temp = Path.Combine(Path.GetTempPath(), "CodexLauncher-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try {
            string path = Path.Combine(temp, "profiles.xml");
            var profiles = LoadFile(path);
            string id = Guid.NewGuid().ToString("N");
            profiles.Add(new AccountProfile(id, "Third account"));
            profiles[0].Name = "Personal";
            SaveFile(path, profiles);
            var result = LoadFile(path);
            if (result.Count != 3 || result[0].Name != "Personal" || result[2].Id != id)
                throw new InvalidOperationException("Profile settings round-trip failed.");
            result[2].Name = "Client";
            SaveFile(path, result);
            if (LoadFile(path)[2].Name != "Client" || Profiles.IsId("..\\other") || Profiles.DataRoot("secondary") != Path.Combine(Profiles.Root, "Secondary"))
                throw new InvalidOperationException("Profile migration or update check failed.");
        } finally { Directory.Delete(temp, true); }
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

    internal static void LaunchSecondary(PackageInfo info, string id)
    {
        Profiles.Initialize(id);
        using (Runspace rs = OpenAppx())
        using (PowerShell ps = PowerShell.Create())
        {
            ps.Runspace = rs;
            ps.AddCommand("Invoke-CommandInDesktopPackage")
              .AddParameter("PackageFamilyName", info.Family)
              .AddParameter("AppId", info.AppId)
              .AddParameter("Command", Assembly.GetExecutingAssembly().Location)
              .AddParameter("Args", "--profile-child " + id)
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
    internal static void LaunchInPackage(string id)
    {
        string fullName = QueryPackage(GetCurrentPackageFullName);
        if (!fullName.StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Unexpected package identity; secondary launch stopped.");
        string install = QueryPackage(GetCurrentPackagePath);
        XmlDocument manifest = new XmlDocument { XmlResolver = null };
        manifest.Load(Path.Combine(install, "AppxManifest.xml"));
        string exe = ResolveExe(install, AppEntry(manifest));
        if (!Profiles.IsId(id) || id == "main" || !ProfileStore.Load().Any(p => p.Id == id))
            throw new InvalidOperationException("Unknown isolated profile.");
        Profiles.Initialize(id);
        ProcessStartInfo start = new ProcessStartInfo {
            FileName = exe,
            Arguments = "--user-data-dir=\"" + Profiles.UserData(id) + "\"",
            UseShellExecute = false
        };
        start.EnvironmentVariables["CODEX_HOME"] = Profiles.CodexHome(id);
        Process.Start(start);
    }
}

internal sealed class LauncherWindow
{
    private Window window;
    private TextBlock status, packageStatus;
    private Ellipse dot;
    private Button all, refresh, folder, add;
    private ItemsControl accounts;
    private PackageInfo info;
    private DispatcherTimer timer;
    private ObservableCollection<AccountProfile> profiles;
    private Queue<AccountProfile> pending;
    private int launchCount;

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

    internal LauncherWindow(bool validate = false)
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
        accounts = Find<ItemsControl>("AccountList"); add = Find<Button>("AddButton");
        all = Find<Button>("BothButton"); refresh = Find<Button>("RefreshButton"); folder = Find<Button>("FolderButton");
        profiles = validate ? new ObservableCollection<AccountProfile> {
            new AccountProfile("main", "Main account"), new AccountProfile("secondary", "Second account"),
            new AccountProfile(Guid.NewGuid().ToString("N"), "Third account")
        } : ProfileStore.Load();
        accounts.ItemsSource = profiles;
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += delegate { timer.Stop(); NextLaunch(); };
        accounts.AddHandler(Button.ClickEvent, new RoutedEventHandler(AccountClick));
        add.Click += delegate { AddProfile(); };
        all.Click += delegate { LaunchAll(); };
        refresh.Click += delegate { Detect(); };
        folder.Click += delegate {
            try {
                Profiles.EnsureDirectory(Profiles.Root);
                Process.Start(new ProcessStartInfo { FileName = Profiles.Root, UseShellExecute = true });
            } catch (Exception ex) { SetStatus(ex.Message, true); }
        };
        window.Closed += delegate { timer.Stop(); };
    }

    private void SetStatus(string message, bool error = false)
    {
        status.Text = message;
        status.Foreground = Brush(error ? "#FCA5A5" : "#ADB5C3");
    }

    private void SetBusy(bool busy)
    {
        accounts.IsEnabled = add.IsEnabled = refresh.IsEnabled = folder.IsEnabled = !busy;
        accounts.Tag = !busy && info != null;
        all.IsEnabled = !busy && info != null;
    }

    private void Detect()
    {
        SetBusy(true);
        try {
            info = PackageLauncher.Detect();
            packageStatus.Text = "Codex installed  |  " + info.Version;
            dot.Fill = Brush("#80D7AF");
            SetStatus("Ready. Launch each new profile separately to sign in.");
        } catch (Exception ex) {
            info = null; packageStatus.Text = "Desktop app unavailable"; dot.Fill = Brush("#FCA5A5");
            SetStatus(ex.Message, true);
        } finally { SetBusy(false); }
    }

    private void AccountClick(object sender, RoutedEventArgs e)
    {
        Button button = e.Source as Button;
        AccountProfile profile = button == null ? null : button.DataContext as AccountProfile;
        if (profile == null) return;
        if (Equals(button.Tag, "Rename")) { e.Handled = true; RenameProfile(profile); }
        else if (Equals(button.Tag, "Launch")) { e.Handled = true; Request(profile); }
    }

    private string AskName(AccountProfile existing)
    {
        var dialog = new Window {
            Owner = window, Title = existing == null ? "Add account" : "Rename account",
            Width = 400, Height = 240, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush("#151820"), Foreground = Brush("#EDF0F8"), FontFamily = new FontFamily("Segoe UI"), ShowInTaskbar = false,
            Icon = window.Icon
        };
        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock { Text = "Account name", FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0,0,0,10) });
        var input = new TextBox {
            Text = existing == null ? "" : existing.Name, MaxLength = 40,
            Background = Brush("#202330"), Foreground = Brush("#EDF0F8"), CaretBrush = Brush("#EDF0F8"),
            BorderBrush = Brush("#45495C"), Padding = new Thickness(10), FontSize = 14
        };
        panel.Children.Add(input);
        var error = new TextBlock { Foreground = Brush("#FCA5A5"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,7,0,7), MinHeight = 20 };
        panel.Children.Add(error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0,0,8,0), Padding = new Thickness(15,8,15,8) };
        var save = new Button { Content = existing == null ? "Add account" : "Save", IsDefault = true, Background = Brush("#B9AEFF"), Foreground = Brush("#19152B"), Padding = new Thickness(15,8,15,8) };
        Style style = window.TryFindResource(typeof(Button)) as Style;
        if (style != null) { cancel.Style = style; save.Style = style; }
        buttons.Children.Add(cancel); buttons.Children.Add(save); panel.Children.Add(buttons);
        dialog.Content = panel;
        string result = null;
        save.Click += delegate {
            try {
                string name = ProfileStore.ValidateName(input.Text);
                if (profiles.Any(p => p != existing && String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("That name is already in use.");
                result = name; dialog.DialogResult = true;
            } catch (Exception ex) { error.Text = ex.Message; }
        };
        dialog.Loaded += delegate { input.Focus(); input.SelectAll(); };
        return dialog.ShowDialog() == true ? result : null;
    }

    private void AddProfile()
    {
        try {
            string name = AskName(null);
            if (name == null) return;
            var profile = new AccountProfile(Guid.NewGuid().ToString("N"), name);
            profiles.Add(profile);
            try { ProfileStore.Save(profiles); }
            catch { profiles.Remove(profile); throw; }
            SetStatus("Added " + name + ". Launch it to sign in separately.");
        } catch (Exception ex) { SetStatus("Could not add account: " + ex.Message, true); }
    }

    private void RenameProfile(AccountProfile profile)
    {
        try {
            string name = AskName(profile);
            if (name == null) return;
            string original = profile.Name;
            profile.Name = name;
            try { ProfileStore.Save(profiles); }
            catch { profile.Name = original; throw; }
            accounts.Items.Refresh();
            SetStatus("Renamed to " + name + ". Your profile data has not moved.");
        } catch (Exception ex) { SetStatus("Could not rename account: " + ex.Message, true); }
    }

    private void Launch(AccountProfile profile)
    {
        if (profile.IsMain) PackageLauncher.LaunchMain(info);
        else PackageLauncher.LaunchSecondary(info, profile.Id);
    }

    private void Request(AccountProfile profile)
    {
        SetBusy(true);
        try {
            info = PackageLauncher.Detect();
            Launch(profile);
            SetStatus("Launch requested for " + profile.Name + ". Verify the account in its Codex window.");
        } catch (Exception ex) { SetStatus("Launch failed: " + ex.Message, true); }
        finally { SetBusy(false); }
    }

    private void LaunchAll()
    {
        SetBusy(true);
        try {
            info = PackageLauncher.Detect();
            pending = new Queue<AccountProfile>(profiles);
            launchCount = pending.Count;
            NextLaunch();
        } catch (Exception ex) {
            SetStatus("Launch failed: " + ex.Message, true);
            SetBusy(false);
        }
    }

    private void NextLaunch()
    {
        try {
            if (pending == null || pending.Count == 0) { SetBusy(false); return; }
            AccountProfile profile = pending.Dequeue();
            Launch(profile);
            if (pending.Count == 0) {
                SetStatus("Launch requested for all " + launchCount + " accounts. Check each Codex window.");
                SetBusy(false);
            } else {
                SetStatus("Requested " + profile.Name + ". Next profile in 3 seconds (" + pending.Count + " remaining).");
                timer.Start();
            }
        } catch (Exception ex) {
            timer.Stop(); pending = null;
            SetStatus("Launch sequence stopped: " + ex.Message, true); SetBusy(false);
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
            if (args.Length == 2 && args[0] == "--profile-child") {
                PackageLauncher.LaunchInPackage(args[1]);
                return 0;
            }
            if (args.Length != 0 && !validate)
                throw new InvalidOperationException("Unknown launcher argument.");
            if (validate) {
                new LauncherWindow(true);
                ProfileStore.ValidateRoundTrip();
            } else {
                bool acquired;
                using (var mutex = new Mutex(true, "Local\\CodexLauncher.ProfileManager", out acquired)) {
                    if (!acquired) throw new InvalidOperationException("Codex Launcher is already open.");
                    try { new LauncherWindow().Show(); }
                    finally { mutex.ReleaseMutex(); }
                }
            }
            return 0;
        } catch (Exception ex) {
            if (!validate) MessageBox.Show(ex.Message, "Codex Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
    }
}
