param([switch]$VerifyOnly, [switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$target = 'D:\File\FFXIV\Plugins\PerigeeCN'
if (!$VerifyOnly -and !$SkipBuild) { & "$PSScriptRoot\build.ps1" }
$out = (Resolve-Path "$PSScriptRoot\bin\Release\net10.0-windows8.0").Path
$files = @{}
foreach ($f in Get-ChildItem -LiteralPath $out -File -Recurse) {
    $files[$f.FullName.Substring($out.Length+1)] = $f.FullName
}
$files['LICENSE'] = (Resolve-Path "$PSScriptRoot\..\LICENSE").Path
$guide = @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.md')
if ($guide.Count -ne 1) { throw 'Expected one CN user guide' }
$files[$guide[0].Name] = $guide[0].FullName
if (!$files.ContainsKey('PerigeeCN.dll') -or !$files.ContainsKey('PerigeeCN.json')) {throw 'Incomplete build'}
$changed = @($files.Keys | Where-Object {
    $dst = Join-Path $target $_
    !(Test-Path -LiteralPath $dst -PathType Leaf) -or (Get-FileHash -LiteralPath $dst).Hash -ne (Get-FileHash -LiteralPath $files[$_]).Hash
})
if ($changed.Count) {
    if ($VerifyOnly) {throw "Changed files: $changed"}
    if (Get-Process -Name ffxiv_dx11,ffxiv -ErrorAction SilentlyContinue) {throw 'Close FFXIV before publishing. No files changed.'}
    $backup = Join-Path $PSScriptRoot ('obj\backups\'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    foreach ($key in $changed) {
        $dst = Join-Path $target $key
        if (Test-Path -LiteralPath $dst) {
            $save = Join-Path $backup $key
            [void][IO.Directory]::CreateDirectory((Split-Path $save))
            Copy-Item -LiteralPath $dst -Destination $save
        }
    }
    foreach ($key in ($changed | Sort-Object {$_ -eq 'PerigeeCN.dll'})) {
        $dst = Join-Path $target $key
        [void][IO.Directory]::CreateDirectory((Split-Path $dst))
        Copy-Item -LiteralPath $files[$key] -Destination $dst -Force
        if ((Get-FileHash -LiteralPath $dst).Hash -ne (Get-FileHash -LiteralPath $files[$key]).Hash) {throw "Copy failed: $key"}
    }
}
Write-Host "Verified $($files.Count) files at $target; updated $($changed.Count)."
