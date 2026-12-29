# Windows x64, .NET Framework 4.8. Run .\build.ps1 from a source checkout.
# For an offline build, supply -ReleaseZip and -CompilerPackage (Roslyn 4.12.0).
[CmdletBinding()]
param(
    [string]$ReleaseZip,
    [string]$CompilerPackage,
    [switch]$Verify
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$spec = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'build.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$work = Join-Path $PSScriptRoot '.build'
$target = Join-Path $PSScriptRoot ('dist\RiichiDesk-' + $spec.tag)
$null = New-Item -ItemType Directory -Path $work,$target -Force

function Get-CheckedFile([string]$LocalPath, [string]$Url, [string]$Digest) {
    if (!$LocalPath) {
        $LocalPath = Join-Path $work ([IO.Path]::GetFileName($Url))
        if (!(Test-Path -LiteralPath $LocalPath -PathType Leaf) -or
            (Get-FileHash -LiteralPath $LocalPath -Algorithm SHA256).Hash -ne $Digest) {
            Invoke-WebRequest -UseBasicParsing -Uri $Url -OutFile $LocalPath
        }
    }
    $fullPath = (Resolve-Path -LiteralPath $LocalPath).Path
    if ((Get-FileHash -LiteralPath $fullPath -Algorithm SHA256).Hash -ne $Digest) {
        throw "SHA-256 mismatch for $fullPath"
    }
    return $fullPath
}

function Copy-ArchiveFiles([string]$Archive, [string]$Prefix, [string]$Output, [string]$Pattern) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        foreach ($item in $zip.Entries) {
            if (!$item.FullName.StartsWith($Prefix, [StringComparison]::Ordinal)) { continue }
            $name = $item.FullName.Substring($Prefix.Length)
            if ($name -notmatch $Pattern -or $name -match '[\\:]|\.\.' -or !$item.Name) { continue }
            $dest = Join-Path $Output $name
            $null = New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest)
            [IO.Compression.ZipFileExtensions]::ExtractToFile($item, $dest, $true)
        }
    } finally {
        $zip.Dispose()
    }
}

$exe = Join-Path $work 'RiichiDesk.exe'
$flags = @('/nologo','/target:winexe','/optimize+','/codepage:65001',"/out:$exe")
if ($spec.sl) {
    $package = Get-CheckedFile $CompilerPackage 'https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/4.12.0/microsoft.net.compilers.toolset.4.12.0.nupkg' 'fe24ef31a6ffcb7c49383d2fd362763dee291ad9b9d98cc0c19ef80203b99ebc'
    $runtime = Get-CheckedFile $ReleaseZip 'https://github.com/swpancx/RiichiDesk/releases/download/v3.5.2/RiichiDesk-v3.5.2.zip' '0b041ce98a49868715a5d3e85268ad7a390b8c7bb577796fabef42be71785a3b'
    $tools = Join-Path $work 'roslyn-4.12.0'
    Copy-ArchiveFiles $package 'tasks/net472/' $tools '^[^/]+\.(exe|config|dll|rsp)$'
    $compiler = Join-Path $tools 'csc.exe'
    # Reuse only the runtime, model weights and notices. Always compile the application locally.
    $pattern = '^(?:[^/]+\.dll|sl_model\.onnx|licenses/[^/]+)$'
    if ($spec.models) { $pattern += '|^models/Top[1-3]-E[1-4]\.onnx$' }
    if ($spec.temporal) { $pattern += '|^models/SL-v2-E4\.onnx$' }
    if ($spec.tag -eq 'v3.5.2') { $pattern += '|^[^/]+\.(txt|md)$' }
    Copy-ArchiveFiles $runtime 'RiichiDesk-v3.5.2/' $target $pattern
    if ($spec.models -and !$spec.temporal) {
        [IO.File]::WriteAllText((Join-Path $target 'models\use-top1'), '4')
    }
    $flags += @('/utf8output','/deterministic+','/platform:x64','/main:RiichiDesk.Program',"/lib:$target")
} else {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
}
foreach ($license in 'NOTICE.txt','APACHE-2.0.txt') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot "assets\$license") -Destination $target -Force
}
foreach ($lib in $spec.libs) { $flags += "/r:$lib" }
foreach ($item in $spec.resources) { $flags += "/resource:$PSScriptRoot\$item" }
foreach ($file in $spec.sources) { $flags += (Join-Path $PSScriptRoot $file) }
& $compiler @flags
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)" }
$program = Join-Path $target ("RiichiDesk-" + $spec.tag + '.exe')
Copy-Item -LiteralPath $exe -Destination $program -Force
$hash = (Get-FileHash -LiteralPath $program -Algorithm SHA256).Hash
Write-Output "$program  SHA256 $hash"
if ($Verify) {
    if ($spec.sha256 -and $hash -ne $spec.sha256) { throw 'Executable differs from the archived build' }
    $testSource = Join-Path $PSScriptRoot 'tests\VerifyPackage.cs'
    if (Test-Path -LiteralPath $testSource) {
        $test = Join-Path $work 'VerifyPackage.exe'
        & $compiler /nologo /target:exe /platform:x64 /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$test" $testSource
        if ($LASTEXITCODE -ne 0) { throw 'Could not compile package test' }
        $runner = Join-Path $target 'VerifyPackage.exe'
        if (Test-Path -LiteralPath $runner) { throw "Test path already exists: $runner" }
        Copy-Item -LiteralPath $test -Destination $runner
        try {
            & $runner $program $spec.tag.Substring(1)
            if ($LASTEXITCODE -ne 0) { throw "Model test failed ($LASTEXITCODE)" }
        } finally {
            Remove-Item -LiteralPath $runner
        }
    }
}
