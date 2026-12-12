#Requires -Version 5.1
# Uninstall / 复用安装脚本的文件清单、归属检查和正常退出流程。
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Install.ps1') -Uninstall
