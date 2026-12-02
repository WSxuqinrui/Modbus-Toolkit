param([switch]$BuildOnly)
& (Join-Path $PSScriptRoot '编译2.9.2.ps1') -BuildOnly:$BuildOnly
