$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    $v = [regex]::Match((Get-Content src\Luma.cs -Raw -Encoding UTF8),'ReleaseVersion\s*=\s*"(\d+\.\d+\.\d+)"').Groups[1].Value
    $base = "artifacts\Luma-$v-win-x64-standard"
    $file = "Luma-$v.exe"
    $expected = (Get-Content "$base.zip.sha256" -Raw).Split(' ')[0]
    if ((Get-FileHash "$base.zip").Hash -ne $expected) { throw "ZIP checksum mismatch" }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path "$base.zip").Path)
    try {
        $paths = $zip.Entries.FullName -replace '\\','/'
        foreach ($entry in @($file,'LICENSE','NOTICE','licenses/AF-Media-Bar.txt','docs/PRIVACY.md','docs/THIRD_PARTY.md')) {
            if ($paths -notcontains $entry) { throw "Missing $entry" }
        }
        if ($paths -match '\.(onnx|dll|obj|pdb|lrc|tr|yrc|log|tsv|voice1|offset|wav|mp3)$' -or @($paths -match '\.exe$').Count -ne 1) {
            throw 'Unexpected file in standard package'
        }
        $stream = $zip.GetEntry($file).Open()
        try {
            if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash "$base\$file").Hash) { throw "Executable mismatch" }
        } finally { $stream.Dispose() }
        $asm = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path "$base\$file").Path))
        if ($asm.GetManifestResourceNames() -notcontains 'CHANGELOG.md') { throw 'Missing embedded changelog' }
        if ($asm.GetManifestResourceNames() -match '(onnx|LumaVoice|\.dll$)') { throw 'Unexpected voice resources' }
        Write-Host "Standard package $v verified"
    } finally { $zip.Dispose() }
} finally { Pop-Location }
