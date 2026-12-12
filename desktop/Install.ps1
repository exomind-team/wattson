#Requires -Version 5.1
# Install / 当前用户安装。示例：.\Install.ps1 -Port COM4 -StartAtLogin
# Upgrade / 从新解压的目录再次运行，已有串口设置和自启选择会保留。
[CmdletBinding(DefaultParameterSetName = 'Install')]
param(
    [Parameter(ParameterSetName = 'Install')]
    [ValidatePattern('^COM[1-9][0-9]{0,4}$')]
    [string]$Port,
    [Parameter(ParameterSetName = 'Install')]
    [switch]$StartAtLogin,
    [Parameter(ParameterSetName = 'Install')]
    [switch]$NoLaunch,
    [Parameter(Mandatory, ParameterSetName = 'Uninstall')]
    [switch]$Uninstall
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\Wattson'
$desktopExe = Join-Path $installDir 'Wattson.Desktop.exe'
$collectorExe = Join-Path $installDir 'wattson.exe'
$dataDir = Join-Path $env:LOCALAPPDATA 'Wattson'
$portFile = Join-Path $dataDir 'port.txt'
$marker = Join-Path $installDir '.wattson-install'
$identity = 'Wattson.Desktop.UserInstall.v1'
$files = @('wattson.exe', 'Wattson.Desktop.exe', 'windows.md', 'Uninstall.ps1', 'Install.ps1')

# Ownership / 只维护本安装器放置的文件，拒绝覆盖同名程序和链接。
function Assert-WattsonPlainPath([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        $item = Get-Item -LiteralPath $Path -Force
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "不处理符号链接或目录联接：$Path"
        }
    }
}

Assert-WattsonPlainPath $installDir
Assert-WattsonPlainPath $marker
if (-not $Uninstall -and $PSScriptRoot -eq $installDir) {
    throw '请从新解压的发布包运行安装脚本。'
}
$installed = Test-Path -LiteralPath $marker -PathType Leaf
if ($installed -and [IO.File]::ReadAllText($marker) -ne $identity) {
    throw '安装标记不匹配，已保留原目录。'
}
if ($Uninstall -and -not $installed) {
    Write-Output '没有找到本安装器管理的 Wattson，未删除文件。'
    return
}
foreach ($file in $files) {
    $target = Join-Path $installDir $file
    Assert-WattsonPlainPath $target
    if ((Test-Path -LiteralPath $target) -and (-not $installed -or [IO.Directory]::Exists($target))) {
        throw "同名文件或目录已存在，未覆盖：$target"
    }
    if (-not $Uninstall -and -not [IO.File]::Exists((Join-Path $PSScriptRoot $file))) {
        throw "缺少 $file，请完整解压 Windows 发布包后再运行。"
    }
}

# Shortcuts / 仅使用当前用户的开始菜单和启动文件夹。
$shell = New-Object -ComObject WScript.Shell
$folders = @('Programs')
if ($StartAtLogin -or $Uninstall) { $folders += 'Startup' }
$links = foreach ($folder in $folders) {
    $linkPath = Join-Path ([Environment]::GetFolderPath($folder)) 'Wattson.lnk'
    Assert-WattsonPlainPath $linkPath
    $link = $shell.CreateShortcut($linkPath)
    if (Test-Path -LiteralPath $linkPath) {
        if ($link.TargetPath -ne $desktopExe) {
            if ($Uninstall) { continue }
            throw "快捷方式指向其他程序，未覆盖：$linkPath"
        }
    } elseif ($Uninstall) {
        continue
    }
    $link
}

# Graceful exit / 核对路径和会话后请求桌面程序正常退出，不强杀进程。
if ($installed) {
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $running = Get-Process -Name 'Wattson.Desktop' -ErrorAction SilentlyContinue |
        Where-Object { $_.SessionId -eq $session -and $_.Path -eq $desktopExe }
    if ($running) {
        $signal = Start-Process -FilePath $desktopExe -ArgumentList '--exit' -WorkingDirectory $installDir -WindowStyle Hidden -PassThru
        foreach ($process in @($signal) + @($running)) {
            if (-not $process.WaitForExit(10000)) {
                throw 'Wattson 尚未退出，请从托盘退出后重试。'
            }
        }
    }
    $busy = Get-Process -Name 'wattson', 'Wattson.Desktop' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -in @($collectorExe, $desktopExe) }
    if ($busy) { throw '安装目录内的程序仍在使用中，请正常退出后重试。' }
}

if ($Uninstall) {
    # Preserve user data / 只移除安装清单中的文件，保留设置、历史与用户文件。
    foreach ($link in $links) { Remove-Item -LiteralPath $link.FullName }
    foreach ($file in $files) {
        $target = Join-Path $installDir $file
        if ([IO.File]::Exists($target)) { Remove-Item -LiteralPath $target }
    }
    Remove-Item -LiteralPath $marker
    if (-not (Get-ChildItem -LiteralPath $installDir -Force)) {
        [IO.Directory]::Delete($installDir)
    }
    Write-Output '已卸载 Wattson，保留用户设置与历史。'
    return
}

[void][IO.Directory]::CreateDirectory($installDir)
if (-not $installed) { [IO.File]::WriteAllText($marker, $identity) }
foreach ($file in $files) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $installDir
}
foreach ($link in $links) {
    $link.TargetPath = $desktopExe
    $link.WorkingDirectory = $installDir
    $link.Arguments = ''
    $link.Description = 'Wattson 任务栏功耗监控'
    $link.Save()
}

# Optional first port / 不探测硬件，不固定快捷方式的串口，后续由桌面程序管理。
$launch = @{ FilePath = $desktopExe; WorkingDirectory = $installDir }
if ($Port -and -not (Test-Path -LiteralPath $portFile)) {
    if ($NoLaunch) {
        [void][IO.Directory]::CreateDirectory($dataDir)
        [IO.File]::WriteAllText($portFile, $Port.ToUpperInvariant())
    } else {
        $launch.ArgumentList = @('--port', $Port.ToUpperInvariant())
    }
}
if (-not $NoLaunch) { Start-Process @launch }
Write-Output "已安装 Wattson：$installDir"
