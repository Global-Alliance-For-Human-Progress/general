# Shared build step. Compiles the shared engine plus one screensaver's own files into one program,
# with the C# compiler that ships with Windows (no SDK needed). Dot-source this, then call Build-Saver.
$script:CoreDir = $PSScriptRoot

function Build-Saver {
    param(
        [Parameter(Mandatory = $true)][string]$Name,      # program name, e.g. HackerLock
        [Parameter(Mandatory = $true)][string]$AppDir,    # the screensaver's own folder
        [Parameter(Mandatory = $true)][string[]]$AppFiles, # its own source files, relative to AppDir
        [Parameter(Mandatory = $true)][string]$OutDir,
        [string]$DataDir = ""                              # a folder of data files to put beside the program (optional)
    )
    $ErrorActionPreference = 'Stop'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }
    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $sources = @('Program.cs', 'Theme.cs', 'Scenes.cs', 'Saver.cs' | ForEach-Object { Join-Path $script:CoreDir $_ }) +
               ($AppFiles | ForEach-Object { Join-Path $AppDir $_ })
    $exe = Join-Path $OutDir "$Name.exe"
    & $csc /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" `
        /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Device.dll $sources
    if ($LASTEXITCODE -ne 0) { throw "Compile of $Name failed" }
    # A screensaver is just an exe named .scr. The .exe copy is for the hotkey shortcut, because
    # running a .scr through the shell tacks on its own arguments.
    Copy-Item $exe (Join-Path $OutDir "$Name.scr") -Force
    if ($DataDir -and (Test-Path $DataDir)) {
        $dest = Join-Path $OutDir (Split-Path $DataDir -Leaf)
        New-Item -ItemType Directory -Force -Path $dest | Out-Null
        Copy-Item (Join-Path $DataDir "*") $dest -Recurse -Force
    }
    Write-Host "Built $exe and $Name.scr"
}
