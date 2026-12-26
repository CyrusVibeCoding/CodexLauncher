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
        Title="Codex Launcher" Width="570" Height="590" MinWidth="490" MinHeight="535"
        WindowStartupLocation="CenterScreen" Background="#0F1117" Foreground="#F2F3F8"
        FontFamily="Segoe UI" ResizeMode="CanResizeWithGrip" UseLayoutRounding="True">
  <Window.Resources>
    <Style TargetType="Button">
      <Setter Property="Foreground" Value="#EDF0F8"/>
      <Setter Property="Background" Value="#242735"/>
      <Setter Property="BorderBrush" Value="#333748"/>
      <Setter Property="BorderThickness" Value="1"/>
      <Setter Property="FontSize" Value="13"/>
      <Setter Property="FontWeight" Value="SemiBold"/>
      <Setter Property="Padding" Value="17,10"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="surface" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="10" Padding="{TemplateBinding Padding}">
              <ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center" RecognizesAccessKey="True"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="surface" Property="Opacity" Value="0.87"/><Setter TargetName="surface" Property="BorderBrush" Value="#A99BFA"/></Trigger>
              <Trigger Property="IsPressed" Value="True"><Setter TargetName="surface" Property="Opacity" Value="0.7"/></Trigger>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="surface" Property="BorderBrush" Value="#C6BAFF"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="surface" Property="Opacity" Value="0.42"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>
  <ScrollViewer VerticalScrollBarVisibility="Auto" HorizontalScrollBarVisibility="Disabled">
    <StackPanel Margin="30,26,30,22">
      <Grid Margin="0,0,0,25">
        <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
        <Border Width="52" Height="52" Background="#191C2B" BorderBrush="#33374C" BorderThickness="1" CornerRadius="14" VerticalAlignment="Center">
          <Canvas Width="40" Height="40" HorizontalAlignment="Center" VerticalAlignment="Center">
            <Rectangle Canvas.Left="5" Canvas.Top="5" Width="23" Height="19" RadiusX="4" RadiusY="4" Stroke="#7B83BB" StrokeThickness="1.7" Fill="#24283D"/>
            <Rectangle Canvas.Left="10" Canvas.Top="11" Width="24" Height="21" RadiusX="4" RadiusY="4" Fill="#A99BFA" Stroke="#C6BAFF" StrokeThickness="0.7"/>
            <Path Data="M 15,17 L 19,21 L 15,25 M 23,25 L 29,25" Stroke="#211D39" StrokeThickness="2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
          </Canvas>
        </Border>
        <StackPanel Grid.Column="1" Margin="15,0,0,0" VerticalAlignment="Center">
          <TextBlock Text="Codex Launcher" FontSize="26" FontWeight="SemiBold"/>
          <TextBlock Text="Manage your Codex desktop profiles" FontSize="12" Foreground="#9299AB" Margin="0,4,0,0"/>
        </StackPanel>
      </Grid>
      <Border Background="#171A24" BorderBrush="#292D3B" BorderThickness="1" CornerRadius="11" Padding="13,8" Margin="0,0,0,20">
        <DockPanel LastChildFill="True">
          <Button x:Name="RefreshButton" Content="Refresh" DockPanel.Dock="Right" Padding="12,5" FontSize="11" Background="#222632" Margin="9,0,0,0"/>
          <Ellipse x:Name="PackageDot" Width="8" Height="8" Fill="#9299AB" Margin="0,0,10,0" VerticalAlignment="Center" DockPanel.Dock="Left"/>
          <TextBlock x:Name="PackageStatus" Text="Detecting installed app..." Foreground="#BDC4D3" FontSize="12" VerticalAlignment="Center" TextWrapping="Wrap"/>
        </DockPanel>
      </Border>
      <TextBlock Text="Accounts" Foreground="#E2E5EF" FontSize="14" FontWeight="SemiBold" Margin="0,0,0,10"/>
      <Border Background="#181B25" BorderBrush="#2A2E3D" BorderThickness="1" CornerRadius="15" Padding="16" Margin="0,0,0,10">
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width="49"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
          <Border Background="#203A34" BorderBrush="#31594B" BorderThickness="1" Width="46" Height="46" CornerRadius="13" VerticalAlignment="Center" HorizontalAlignment="Left">
            <Canvas Width="26" Height="26" VerticalAlignment="Center" HorizontalAlignment="Center">
              <Ellipse Canvas.Left="9" Canvas.Top="3" Width="8" Height="8" Stroke="#A0E7C8" StrokeThickness="1.6"/>
              <Path Data="M 4,23 L 4,20 C 4,16 7,14 13,14 C 19,14 22,16 22,20 L 22,23" Stroke="#A0E7C8" StrokeThickness="1.8" StrokeStartLineCap="Round" StrokeEndLineCap="Round"/>
            </Canvas>
          </Border>
          <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="12,0,12,0">
            <TextBlock Text="Main account" FontSize="15" FontWeight="SemiBold"/>
            <TextBlock Text="Your existing Codex session" Foreground="#989FB0" FontSize="12" Margin="0,5,0,0" TextWrapping="Wrap"/>
          </StackPanel>
          <Button Grid.Column="2" x:Name="MainButton" VerticalAlignment="Center" IsEnabled="False" AutomationProperties.Name="Launch main account">
            <StackPanel Orientation="Horizontal">
              <TextBlock Text="Launch" VerticalAlignment="Center"/>
              <Path Data="M 1,5 L 10,5 M 6,1 L 10,5 L 6,9" Stroke="#B8C0D2" StrokeThickness="1.5" StrokeLineJoin="Round" StrokeStartLineCap="Round" StrokeEndLineCap="Round" Margin="8,0,0,0" VerticalAlignment="Center"/>
            </StackPanel>
          </Button>
        </Grid>
      </Border>
      <Border Background="#181B25" BorderBrush="#2A2E3D" BorderThickness="1" CornerRadius="15" Padding="16" Margin="0,0,0,20">
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width="49"/><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
          <Border Background="#302843" BorderBrush="#4B3F69" BorderThickness="1" Width="46" Height="46" CornerRadius="13" VerticalAlignment="Center" HorizontalAlignment="Left">
            <Canvas Width="26" Height="26" VerticalAlignment="Center" HorizontalAlignment="Center">
              <Rectangle Canvas.Left="3" Canvas.Top="3" Width="14" Height="13" RadiusX="3" RadiusY="3" Stroke="#8F82D7" StrokeThickness="1.5"/>
              <Rectangle Canvas.Left="9" Canvas.Top="9" Width="14" Height="14" RadiusX="3" RadiusY="3" Stroke="#C7B9FF" StrokeThickness="1.6" Fill="#302843"/>
              <Path Data="M 13,14 L 16,17 L 13,20" Stroke="#C7B9FF" StrokeThickness="1.5" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round"/>
            </Canvas>
          </Border>
          <StackPanel Grid.Column="1" VerticalAlignment="Center" Margin="12,0,12,0">
            <TextBlock Text="Second account" FontSize="15" FontWeight="SemiBold"/>
            <TextBlock Text="Separate sign-in and local data" Foreground="#989FB0" FontSize="12" Margin="0,5,0,0" TextWrapping="Wrap"/>
          </StackPanel>
          <Button Grid.Column="2" x:Name="SecondButton" VerticalAlignment="Center" IsEnabled="False" AutomationProperties.Name="Launch second account">
            <StackPanel Orientation="Horizontal">
              <TextBlock Text="Launch" VerticalAlignment="Center"/>
              <Path Data="M 1,5 L 10,5 M 6,1 L 10,5 L 6,9" Stroke="#B8C0D2" StrokeThickness="1.5" StrokeLineJoin="Round" StrokeStartLineCap="Round" StrokeEndLineCap="Round" Margin="8,0,0,0" VerticalAlignment="Center"/>
            </StackPanel>
          </Button>
        </Grid>
      </Border>
      <Button x:Name="BothButton" Foreground="#19152B" BorderBrush="#CABDFF" Padding="16,14" FontSize="14" IsEnabled="False" AutomationProperties.Name="Launch both accounts">
        <Button.Background>
          <LinearGradientBrush StartPoint="0,0" EndPoint="1,1">
            <GradientStop Color="#C9BEFF" Offset="0"/>
            <GradientStop Color="#AA9BF6" Offset="1"/>
          </LinearGradientBrush>
        </Button.Background>
        <StackPanel Orientation="Horizontal">
          <Path Data="M 2,1 L 12,7 L 2,13 Z" Fill="#211D39" Width="13" Height="14" Stretch="Uniform" VerticalAlignment="Center" Margin="0,0,10,0"/>
          <TextBlock Text="Launch both accounts" VerticalAlignment="Center"/>
        </StackPanel>
      </Button>
      <Border Background="#151820" BorderBrush="#252938" BorderThickness="1" CornerRadius="10" Padding="13,12" Margin="0,13,0,0">
        <Grid>
          <Grid.ColumnDefinitions><ColumnDefinition Width="23"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
          <Canvas Width="17" Height="17" VerticalAlignment="Top" Margin="0,2,0,0">
            <Ellipse Canvas.Left="1" Canvas.Top="1" Width="15" Height="15" Stroke="#9299AB" StrokeThickness="1.3"/>
            <Ellipse Canvas.Left="7.2" Canvas.Top="4" Width="2.5" Height="2.5" Fill="#9299AB"/>
            <Path Data="M 8.5,8 L 8.5,12" Stroke="#9299AB" StrokeThickness="1.4" StrokeStartLineCap="Round" StrokeEndLineCap="Round"/>
          </Canvas>
          <TextBlock Grid.Column="1" x:Name="Status" Text="Ready. Sign into your second account only inside the isolated window." Foreground="#ADB5C3" FontSize="12" TextWrapping="Wrap" MinHeight="34" VerticalAlignment="Center"/>
        </Grid>
      </Border>
      <DockPanel Margin="0,15,0,0">
        <Button x:Name="FolderButton" DockPanel.Dock="Right" Background="#1C202B" Padding="11,7" FontSize="11" AutomationProperties.Name="Open secondary profile folder">
          <StackPanel Orientation="Horizontal">
            <Path Data="M 1,4 L 1,1 L 5,1 L 7,3 L 13,3 L 13,10 L 1,10 Z" Stroke="#B9C1D2" StrokeThickness="1.2" StrokeLineJoin="Round" Margin="0,0,7,0" VerticalAlignment="Center"/>
            <TextBlock Text="Profile folder" VerticalAlignment="Center"/>
          </StackPanel>
        </Button>
        <TextBlock Text="Unofficial launcher  /  v1.1" Foreground="#82899B" FontSize="11" VerticalAlignment="Center"/>
      </DockPanel>
    </StackPanel>
  </ScrollViewer>
</Window>
'@
    $reader = New-Object System.Xml.XmlNodeReader $xaml
    $window = [Windows.Markup.XamlReader]::Load($reader)
    # The EXE host extracts its embedded icon beside this script.
    $iconPath = Join-Path $PSScriptRoot 'CodexLauncher.ico'
    if (Test-Path -LiteralPath $iconPath -PathType Leaf) {
        try {
            $iconStream = [IO.File]::OpenRead($iconPath)
            try {
                $window.Icon = [Windows.Media.Imaging.BitmapFrame]::Create($iconStream, [Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat, [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
            } finally { $iconStream.Dispose() }
        } catch { } # A missing or invalid icon must not prevent launch.
    }
    $script:packageDot = $window.FindName('PackageDot')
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
            $script:pkgStatus.Text = 'Codex installed  |  ' + $script:packageInfo.Version
            $script:packageDot.Fill = '#80D7AF'
            Set-LaunchEnabled $true
            Set-Status 'Ready. For the first isolated launch, open the second account by itself and check that it requests a separate sign-in.'
        } catch {
            $script:packageInfo = $null
            $script:pkgStatus.Text = 'Desktop app unavailable'
            $script:packageDot.Fill = '#FCA5A5'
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
