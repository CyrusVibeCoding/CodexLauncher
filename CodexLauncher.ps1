# Codex Launcher - independent, unofficial desktop profile launcher.
# No credentials are read, copied, or edited. The original app is not modified.
# Requires Windows PowerShell 5.1 and the installed OpenAI.Codex Appx package.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase

$script:root = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'CodexLauncher'
$script:secondary = Join-Path $script:root 'Secondary'
$script:codexHome = Join-Path $script:secondary 'codex-home'
$script:userData = Join-Path $script:secondary 'user-data'
$script:packageInfo = $null

function Get-CodexInstallation {
    $pkg = Get-AppxPackage -Name 'OpenAI.Codex' | Sort-Object Version -Descending | Select-Object -First 1
    if (-not $pkg) { throw 'The OpenAI.Codex desktop package is not installed for this Windows user. Install the official Windows app first.' }
    $manifest = Get-AppxPackageManifest -Package $pkg.PackageFullName
    $applications = @($manifest.Package.Applications.Application)
    $app = $applications | Where-Object { $_.Id -eq 'App' -and $_.Executable } | Select-Object -First 1
    if (-not $app) {
        $app = $applications | Where-Object { $_.Executable -match '(?i)(ChatGPT|Codex)\.exe$' } | Select-Object -First 1
    }
    if (-not $app) { throw 'The installed package has an unfamiliar application manifest. This launcher cannot safely determine its entry point.' }
    $exe = Join-Path $pkg.InstallLocation ([string]$app.Executable)
    if ([IO.Path]::GetFileName($exe) -notmatch '^(ChatGPT|Codex)\.exe$') {
        $candidate = Join-Path $pkg.InstallLocation 'app\ChatGPT.exe'
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { $exe = $candidate }
        else { throw 'The installed app executable has changed. An updated launcher may be required.' }
    }
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'The desktop executable is not accessible at its registered package location. No permissions were changed.' }
    [pscustomobject]@{
        Family = [string]$pkg.PackageFamilyName
        AppId = [string]$app.Id
        Aumid = ('{0}!{1}' -f $pkg.PackageFamilyName, $app.Id)
        Exe = $exe
        Version = [string]$pkg.Version
    }
}

function Initialize-Secondary {
    foreach ($dir in @($script:root, $script:secondary, $script:codexHome, $script:userData)) {
        [void][IO.Directory]::CreateDirectory($dir)
        $item = Get-Item -LiteralPath $dir -Force
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Profile directory is a junction or symbolic link: $dir. Refusing to launch with uncertain isolation."
        }
    }
}

function Launch-Main($info) {
    Start-Process -FilePath (Join-Path $env:SystemRoot 'explorer.exe') -ArgumentList ('shell:AppsFolder\' + $info.Aumid) -ErrorAction Stop
}

function Launch-Secondary($info) {
    if (-not (Get-Command Invoke-CommandInDesktopPackage -ErrorAction SilentlyContinue)) {
        throw 'Windows does not expose the packaged-app launch command on this PC. This isolation method is unavailable.'
    }
    Initialize-Secondary
    # The packaged process must establish its own environment. Do not globally set CODEX_HOME.
    # Use a Unicode VBScript wrapper so paths containing spaces and non-ASCII characters are preserved.
    $wrapper = Join-Path $script:secondary 'launch-secondary.vbs'
    $wscript = Join-Path $env:SystemRoot 'System32\wscript.exe'
    if (-not (Test-Path -LiteralPath $wscript -PathType Leaf)) { throw 'Windows Script Host is unavailable.' }
    if (Test-Path -LiteralPath $wrapper) {
        if ((Get-Item -LiteralPath $wrapper -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'The generated launch wrapper is a symbolic link. Refusing to overwrite it.'
        }
    }
    function VbsLiteral([string]$value) { '"' + $value.Replace('"','""') + '"' }
    $commandLine = '"' + $info.Exe + '" --user-data-dir="' + $script:userData + '"'
    $lines = @(
        'Option Explicit'
        'Dim sh, command'
        'Set sh = CreateObject("WScript.Shell")'
        ('sh.Environment("PROCESS")("CODEX_HOME") = ' + (VbsLiteral $script:codexHome))
        ('command = ' + (VbsLiteral $commandLine))
        'sh.Run command, 1, False'
    )
    [IO.File]::WriteAllLines($wrapper, [string[]]$lines, [Text.Encoding]::Unicode)
    Invoke-CommandInDesktopPackage -PackageFamilyName $info.Family -AppId $info.AppId -Command $wscript -Args ('"' + $wrapper + '"') -PreventBreakaway -ErrorAction Stop | Out-Null
}

try {
[xml]$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Codex Launcher" Width="560" Height="560" MinWidth="490" MinHeight="540"
        WindowStartupLocation="CenterScreen" Background="#101216" Foreground="#F3F4F6"
        FontFamily="Segoe UI" ResizeMode="CanResizeWithGrip">
  <Window.Resources>
    <Style TargetType="Button">
      <Setter Property="Foreground" Value="#F3F4F6"/>
      <Setter Property="Background" Value="#30343D"/>
      <Setter Property="BorderThickness" Value="0"/>
      <Setter Property="FontSize" Value="13"/>
      <Setter Property="FontWeight" Value="SemiBold"/>
      <Setter Property="Padding" Value="18,10"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="surface" Background="{TemplateBinding Background}" CornerRadius="9" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="surface" Property="Opacity" Value="0.82"/></Trigger>
              <Trigger Property="IsPressed" Value="True"><Setter TargetName="surface" Property="Opacity" Value="0.65"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="surface" Property="Opacity" Value="0.37"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>
  <ScrollViewer VerticalScrollBarVisibility="Auto">
    <Grid Margin="30,26,30,24">
      <Grid.RowDefinitions>
        <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
        <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
      </Grid.RowDefinitions>
      <StackPanel Grid.Row="0">
        <StackPanel Orientation="Horizontal" VerticalAlignment="Center">
          <Border Width="38" Height="38" Background="#E3E8EF" CornerRadius="11">
            <TextBlock Text="&gt;_" FontFamily="Consolas" FontSize="19" FontWeight="Bold" Foreground="#151820" HorizontalAlignment="Center" VerticalAlignment="Center"/>
          </Border>
          <TextBlock Text="Codex Launcher" FontSize="25" FontWeight="SemiBold" Margin="12,0,0,0" VerticalAlignment="Center"/>
        </StackPanel>
        <TextBlock Text="Two accounts. One desktop." Foreground="#A1A8B5" FontSize="13" Margin="0,10,0,18"/>
        <Border Background="#1A1E25" CornerRadius="8" Padding="11,7" Margin="0,0,0,14">
          <DockPanel LastChildFill="True">
            <Button x:Name="RefreshButton" Content="Refresh" DockPanel.Dock="Right" Background="#262B34" Padding="9,4" FontSize="11"/>
            <TextBlock x:Name="PackageStatus" Text="Detecting installed app..." Foreground="#BCC4D1" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap"/>
          </DockPanel>
        </Border>
      </StackPanel>
      <Border Grid.Row="1" Background="#1A1D23" BorderBrush="#30343D" BorderThickness="1" CornerRadius="14" Padding="16" Margin="0,0,0,12">
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width="46"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
          <Border Background="#263D36" Width="40" Height="40" CornerRadius="12" VerticalAlignment="Center" HorizontalAlignment="Left">
            <TextBlock Text="01" Foreground="#8CE0B7" FontWeight="SemiBold" FontSize="15" VerticalAlignment="Center" HorizontalAlignment="Center"/>
          </Border>
          <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="7,0,12,0">
            <TextBlock Text="Main account" FontSize="16" FontWeight="SemiBold"/>
            <TextBlock Text="Your existing Codex profile" Foreground="#A1A8B5" FontSize="12" Margin="0,4,0,0" TextWrapping="Wrap"/>
          </StackPanel>
          <Button Grid.Column="2" x:Name="MainButton" Content="Launch" VerticalAlignment="Center" IsEnabled="False"/>
        </Grid>
      </Border>
      <Border Grid.Row="2" Background="#1A1D23" BorderBrush="#30343D" BorderThickness="1" CornerRadius="14" Padding="16" Margin="0,0,0,15">
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width="46"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
          <Border Background="#35304B" Width="40" Height="40" CornerRadius="12" VerticalAlignment="Center" HorizontalAlignment="Left">
            <TextBlock Text="02" Foreground="#C2B3FF" FontWeight="SemiBold" FontSize="15" VerticalAlignment="Center" HorizontalAlignment="Center"/>
          </Border>
          <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="7,0,12,0">
            <TextBlock Text="Second account" FontSize="16" FontWeight="SemiBold"/>
            <TextBlock Text="Separate local profile" Foreground="#A1A8B5" FontSize="12" Margin="0,4,0,0" TextWrapping="Wrap"/>
          </StackPanel>
          <Button Grid.Column="2" x:Name="SecondButton" Content="Launch" VerticalAlignment="Center" IsEnabled="False"/>
        </Grid>
      </Border>
      <Button Grid.Row="3" x:Name="BothButton" Content="Launch both accounts" Background="#B9AEFF" Foreground="#171425" Padding="16,13" FontSize="14" IsEnabled="False"/>
      <Border Grid.Row="4" Background="#181B21" CornerRadius="9" Padding="12" Margin="0,14,0,0">
        <TextBlock x:Name="Status" Text="Ready. Sign into your second account only inside the isolated window." Foreground="#ADB5C3" FontSize="12" TextWrapping="Wrap" MinHeight="32"/>
      </Border>
      <DockPanel Grid.Row="5" Margin="0,12,0,0">
        <Button x:Name="FolderButton" DockPanel.Dock="Right" Content="Profile folder" Background="#262B34" Padding="11,7" FontSize="11"/>
        <TextBlock Text="Unofficial launcher  /  v1.0" Foreground="#8D95A4" FontSize="11" VerticalAlignment="Center"/>
      </DockPanel>
    </Grid>
  </ScrollViewer>
</Window>
'@
    $reader = New-Object System.Xml.XmlNodeReader $xaml
    $window = [Windows.Markup.XamlReader]::Load($reader)
    $script:status = $window.FindName('Status')
    $script:pkgStatus = $window.FindName('PackageStatus')
    $script:mainButton = $window.FindName('MainButton')
    $script:secondButton = $window.FindName('SecondButton')
    $script:bothButton = $window.FindName('BothButton')
    $script:refreshButton = $window.FindName('RefreshButton')
    $script:folderButton = $window.FindName('FolderButton')

    function Set-Status([string]$message, [bool]$failed = $false) {
        $script:status.Text = $message
        $script:status.Foreground = if ($failed) { '#FCA5A5' } else { '#ADB5C3' }
    }
    function Set-LaunchEnabled([bool]$enabled) {
        $script:mainButton.IsEnabled = $enabled
        $script:secondButton.IsEnabled = $enabled
        $script:bothButton.IsEnabled = $enabled
        $script:refreshButton.IsEnabled = $true
    }
    function Refresh-Installation {
        try {
            $script:packageInfo = Get-CodexInstallation
            $script:pkgStatus.Text = 'Installed  |  Version ' + $script:packageInfo.Version
            Set-LaunchEnabled $true
            Set-Status 'Ready. For the first isolated launch, open account 02 by itself and check that it requests a separate sign-in.'
        } catch {
            $script:packageInfo = $null
            $script:pkgStatus.Text = 'Desktop app unavailable'
            Set-LaunchEnabled $false
            Set-Status $_.Exception.Message $true
        }
    }
    function Request-Launch([string]$which) {
        Set-LaunchEnabled $false
        $script:refreshButton.IsEnabled = $false
        try {
            $script:packageInfo = Get-CodexInstallation
            if ($which -eq 'Main') {
                Launch-Main $script:packageInfo
                Set-Status 'Main account launch requested. Check the Codex window.'
            } elseif ($which -eq 'Second') {
                Launch-Secondary $script:packageInfo
                Set-Status 'Second account launch requested. Verify that a separate window and sign-in appear; do not sign out of the main account.'
            }
        } catch {
            Set-Status ('Launch failed: ' + $_.Exception.Message) $true
        } finally { Set-LaunchEnabled ($null -ne $script:packageInfo) }
    }
    $script:launchTimer = New-Object Windows.Threading.DispatcherTimer
    $script:launchTimer.Interval = [TimeSpan]::FromSeconds(3)
    $script:launchTimer.Add_Tick({
        $script:launchTimer.Stop()
        Request-Launch 'Second'
    })
    $script:mainButton.Add_Click({ Request-Launch 'Main' })
    $script:secondButton.Add_Click({ Request-Launch 'Second' })
    $script:bothButton.Add_Click({
        Set-LaunchEnabled $false
        $script:refreshButton.IsEnabled = $false
        try {
            $script:packageInfo = Get-CodexInstallation
            Launch-Main $script:packageInfo
            Set-Status 'Main account requested. Starting the isolated instance in 3 seconds...'
            $script:launchTimer.Start()
        } catch {
            Set-Status ('Launch failed: ' + $_.Exception.Message) $true
            Set-LaunchEnabled ($null -ne $script:packageInfo)
        }
    })
    $script:refreshButton.Add_Click({ Refresh-Installation })
    $script:folderButton.Add_Click({
        try {
            Initialize-Secondary
            Start-Process -FilePath (Join-Path $env:SystemRoot 'explorer.exe') -ArgumentList ('"' + $script:secondary + '"')
        } catch { Set-Status $_.Exception.Message $true }
    })
    $window.Add_Closed({ $script:launchTimer.Stop() })
    Refresh-Installation
    [void]$window.ShowDialog()
} catch {
    [void][System.Windows.MessageBox]::Show($_.Exception.Message, 'Codex Launcher', 'OK', 'Error')
}
