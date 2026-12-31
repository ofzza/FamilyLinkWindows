# Makes the installer, and a zip with the same program, on Windows. Needs the .NET SDK, and the internet for the first time.
#   .\build.ps1    makes out\FamilyLinkWindows-<version>-installer.exe and out\FamilyLinkWindows-<version>-win-x64.zip
# Nothing is installed: Inno Setup is unpacked into .tools\, and git ignores both folders.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue' # Downloads take many times longer otherwise.
$tools = Join-Path $PSScriptRoot '.tools'
$out = Join-Path $PSScriptRoot 'out'
$project = Join-Path $PSScriptRoot '..\src\FamilyLinkWindows'

# What this makes runs with full rights on other PCs. So it is the official version, and exactly the one that was tried.
# To change it, take the checksum from https://github.com/jrsoftware/issrc/releases
$innoVersion = '7.1.1'
$innoChecksum = '8A5A6711C3766A6E5FB74F280BA0E3551E719CE94538D901FDBD1F8F9920B3F0'

function Get-InnoSetup {
  $folder = Join-Path $tools "inno-$innoVersion"
  $compiler = Join-Path $folder 'ISCC.exe'
  if (Test-Path $compiler) { return $compiler }
  New-Item $tools -ItemType Directory -Force | Out-Null
  $setup = Join-Path $tools "innosetup-$innoVersion-x64.exe"
  Invoke-WebRequest "https://github.com/jrsoftware/issrc/releases/download/is-$($innoVersion -replace '\.', '_')/innosetup-$innoVersion-x64.exe" -OutFile $setup -UseBasicParsing
  if ((Get-FileHash $setup -Algorithm SHA256).Hash -ne $innoChecksum) {
    Remove-Item $setup
    throw 'The downloaded Inno Setup is not the expected one.'
  }
  # Portable means that it only unpacks its files, without administrator rights or a trace in Windows.
  $run = Start-Process $setup "/PORTABLE=1 /CURRENTUSER /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=`"$folder`"" -Wait -PassThru
  Remove-Item $setup
  if ($run.ExitCode -ne 0 -or -not (Test-Path $compiler)) { throw "Inno Setup could not be unpacked ($($run.ExitCode))." }
  $compiler
}

$temp = $env:TEMP, $env:TMP
try {
  New-Item (Join-Path $tools 'temp') -ItemType Directory -Force | Out-Null
  $ownTemp = Join-Path $tools 'temp'
  # Only for Inno Setup, as the SDK keeps things for later there.
  $env:TEMP = $env:TMP = $ownTemp
  $compiler = Get-InnoSetup
  $env:TEMP, $env:TMP = $temp
  if (Test-Path $out) { Remove-Item $out -Recurse -Force }
  $program = Join-Path $out 'program'
  $version = (dotnet msbuild $project -getProperty:Version).Trim()
  # The apps are not normal references of the program, so publishing it does not get their packages.
  dotnet restore (Join-Path $PSScriptRoot '..\FamilyLinkWindows.slnx') --nologo -v quiet
  if ($LASTEXITCODE -ne 0) { throw 'The packages could not be restored.' }
  dotnet publish $project -c Release -r win-x64 --self-contained false -o $program --nologo -v quiet
  if ($LASTEXITCODE -ne 0) { throw 'The program could not be published.' }
  $size = (Get-ChildItem $program -Recurse -File | Measure-Object Length -Sum).Sum
  $env:TEMP = $env:TMP = $ownTemp
  & $compiler /Q "/DVersion=$version" "/DProgram=$program" "/DSize=$size" "/O$out" (Join-Path $PSScriptRoot 'FamilyLinkWindows.iss')
  if ($LASTEXITCODE -ne 0) { throw 'The installer could not be made.' }
  # Without this switch, the PowerShell of Windows writes names with backslashes, which not every program can unpack.
  [AppContext]::SetSwitch('Switch.System.IO.Compression.ZipFile.UseBackslash', $false)
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  [IO.Compression.ZipFile]::CreateFromDirectory($program, (Join-Path $out "FamilyLinkWindows-$version-win-x64.zip"))
  Get-ChildItem $out -File | ForEach-Object { "$($_.FullName) ($([math]::Round($_.Length / 1MB)) MB)" }
}
finally { $env:TEMP, $env:TMP = $temp }
