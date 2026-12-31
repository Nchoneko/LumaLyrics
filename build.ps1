[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$TestSmtc,
    [switch]$Installer,
    [string]$VoiceDir
)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    if ($Installer -and $VoiceDir) { throw 'Installer requires a standard build' }
    $version = [regex]::Match((Get-Content src\Luma.cs -Raw -Encoding UTF8),
        'const string ReleaseVersion\s*=\s*"(\d+\.\d+\.\d+)"').Groups[1].Value
    if (!$version) { throw 'ReleaseVersion is missing' }
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $sdk = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\UnionMetadata'
    $winmd = Get-ChildItem "$sdk\10.*\Windows.winmd" -File |
        Where-Object { [version]$_.Directory.Name -ge [version]'10.0.17763.0' } |
        Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
    $rt = Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Runtime.WindowsRuntime\*\System.Runtime.WindowsRuntime.dll" |
        Select-Object -First 1
    if (!$winmd -or !$rt -or !(Test-Path "$fx\csc.exe")) {
        throw 'Install .NET Framework 4.8 and Windows 10/11 SDK 17763 or later.'
    }
    $flavor = if ($VoiceDir) { 'voice-local' } else { 'standard' }
    $name = "Luma-$version-win-x64-$flavor"
    $out = "artifacts\$name"
    $obj = "artifacts\obj-$flavor"
    New-Item -ItemType Directory -Force -Path $out,$obj,"$out\licenses" | Out-Null
    $exe = "$out\Luma-$version.exe"
    $references = @('System.Runtime.Serialization.dll','System.Xaml.dll','System.Web.Extensions.dll','System.Net.Http.dll',
        'System.IO.Compression.dll','System.Windows.Forms.dll','System.Drawing.dll', "$fx\System.Runtime.dll",
        "$fx\WPF\WindowsBase.dll","$fx\WPF\PresentationCore.dll","$fx\WPF\PresentationFramework.dll",
        $winmd.FullName,$rt.FullName)
    $options = @('/nologo','/codepage:65001','/optimize+','/target:winexe','/platform:x64',
        "/out:$exe",'/win32icon:assets\Luma.ico','/resource:assets\Luma.ico,Luma.ico',
        '/resource:src\Panel.xaml,Panel.xaml','/resource:licenses\AF-Media-Bar.txt,AF-LICENSE.txt',
        '/resource:CHANGELOG.md,CHANGELOG.md','/resource:LICENSE,LICENSE','/resource:NOTICE,NOTICE')
    $options += $references | ForEach-Object { "/r:$_" }
    $manifest = "$obj\VoiceFiles.cs"
    $payload = @()
    if ($VoiceDir) {
        $deps = (Resolve-Path -LiteralPath $VoiceDir).Path
        foreach ($line in Get-Content voice\dependencies.sha256 -Encoding UTF8) {
            if ($line -notmatch '^([a-f0-9]{64})  ([\w.]+)$') { throw 'Invalid voice manifest' }
            $expected = $Matches[1]
            $file = Join-Path $deps $Matches[2]
            if ((Get-FileHash $file -Algorithm SHA256).Hash -ne $expected) { throw "Unexpected file: $file" }
        }
        & .\voice\build.cmd $deps $obj
        if ($LASTEXITCODE) { throw 'C++ worker compilation failed' }
        $payload = @("$obj\LumaVoice.exe","$deps\onnxruntime.dll","$deps\voice.onnx")
        $options += '/resource:licenses\ONNX-Runtime.txt,ORT-LICENSE.txt'
    }
    $names = ($payload | ForEach-Object { '"' + [IO.Path]::GetFileName($_) + '"' }) -join ','
    $digests = ($payload | ForEach-Object { '"' + (Get-FileHash $_).Hash + '"' }) -join ','
    foreach ($path in $payload) { $options += "/resource:$path,$([IO.Path]::GetFileName($path))" }
    "static class VoiceFiles { public static readonly string[] Names={$names}, Hashes={$digests}; public static bool Enabled {get{return Names.Length!=0;}} }" |
        Set-Content $manifest -Encoding ASCII
    $sources = @(Get-ChildItem src\*.cs,tests\*.cs -File | Sort-Object Name | ForEach-Object { $_.FullName })
    & "$fx\csc.exe" @options @sources $manifest
    if ($LASTEXITCODE) { throw 'C# compilation failed' }
    if ($Test -or $TestSmtc) {
        $flags = @('--offline','--test')
        if ($TestSmtc) { $flags += '--test-smtc' }
        $run = Start-Process -WindowStyle Hidden -FilePath $exe -ArgumentList $flags -PassThru
        if (!$run.WaitForExit(120000)) { $run.Kill(); throw 'Smoke test timed out' }
        if ($run.ExitCode -ne 0) { throw 'Smoke test failed. See %TEMP%\LumaTests\<run>\check.txt' }
        Write-Host 'Smoke test passed'
    }
    $files = @('LICENSE','NOTICE','README.md','CHANGELOG.md','CONTRIBUTING.md','SECURITY.md')
    Copy-Item $files -Destination $out
    $files += @('assets','docs','licenses')
    New-Item -ItemType Directory -Force -Path "$out\docs","$out\assets" | Out-Null
    Copy-Item docs\*.md,docs\style.png -Destination "$out\docs"
    Copy-Item assets\Luma.png -Destination "$out\assets"
    Copy-Item licenses\*.txt -Destination "$out\licenses"
    if ($VoiceDir) {
        Write-Host "Local build only: $exe"
    } else {
        $zip = "artifacts\$name.zip"
        $packageFiles = @($exe) + @($files | ForEach-Object { Join-Path $out $_ })
        Compress-Archive -LiteralPath $packageFiles -DestinationPath $zip -Force
        (Get-FileHash $zip).Hash.ToLowerInvariant() + "  $name.zip" | Set-Content "$zip.sha256" -Encoding ASCII
        Write-Host "Built $zip"
        if ($Installer) {
            $compiler = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
                          "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
                Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            if (!$compiler) { $compiler = (Get-Command ISCC.exe -ErrorAction Stop).Source }
            & $compiler /Qp "/DAppVersion=$version" LumaLyrics.iss
            if ($LASTEXITCODE) { throw 'Inno Setup failed' }
            $setup = "LumaLyrics-Setup-$version-x64.exe"
            (Get-FileHash "artifacts\$setup").Hash.ToLowerInvariant() + "  $setup" |
                Set-Content "artifacts\$setup.sha256" -Encoding ASCII
        }
    }
} finally {
    Pop-Location
}
