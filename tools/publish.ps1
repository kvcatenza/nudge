# Builds the portable single-file exe into .\dist
#   pwsh tools\publish.ps1            self-contained (~70 MB, runs anywhere)
#   pwsh tools\publish.ps1 -Small     framework-dependent (~1 MB, needs the .NET 8 Desktop Runtime)
param([switch]$Small)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot\.."
$sc = if ($Small) { 'false' } else { 'true' }
$extra = if ($Small) { @() } else { @('-p:EnableCompressionInSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true') }
dotnet publish src/Nudge.App -c Release -r win-x64 --self-contained $sc -p:PublishSingleFile=true @extra -o dist
Remove-Item dist\*.pdb -ErrorAction SilentlyContinue
Get-Item dist\Nudge.exe | Select-Object FullName, @{n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
