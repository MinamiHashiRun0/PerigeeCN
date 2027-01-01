param(
    [string]$Dotnet = "$PSScriptRoot\..\..\peri-sdk\dotnet.exe",
    [string]$Hooks = "$env:APPDATA\XIVLauncherCN\addon\Hooks\26-12-30-02",
    [string]$Upstream = "$env:APPDATA\XIVLauncherCN\installedPlugins\Perigee\1.1.0.0"
)
$ErrorActionPreference = 'Stop'
if (!(Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
foreach($file in @("$Hooks\Dalamud.dll", "$Hooks\Mono.Cecil.dll", "$Upstream\Perigee.dll")) {
    if (!(Test-Path $file)) { throw "Missing dependency: $file" }
}
$out = "$PSScriptRoot\bin\Release\net10.0-windows8.0"
foreach($suite in 'LinkChecks','PlanChecks') {
    & $Dotnet run --project "$PSScriptRoot\$suite\$suite.csproj"
    if($LASTEXITCODE){throw "$suite failed"}
}
& $Dotnet run --project "$PSScriptRoot\BridgeChecks\Checks.csproj"
if($LASTEXITCODE){throw 'Embedded bridge tests failed'}
& $Dotnet run --project "$PSScriptRoot\Tests\Tests.csproj"
if($LASTEXITCODE){throw 'Dispatch tests failed'}
& $Dotnet run --project "$PSScriptRoot\Locale\Localize.csproj" -- "$PSScriptRoot\..\ICE" "$PSScriptRoot\obj\Localized"
if($LASTEXITCODE){throw 'Localization failed'}
& $Dotnet build "$PSScriptRoot\PerigeeCN.csproj" -c Release "-p:Hooks=$Hooks" "-p:Upstream=$Upstream" | Tee-Object -FilePath "$PSScriptRoot\obj\build.log" | Where-Object { $_ -notmatch 'warning ' }
if($LASTEXITCODE){throw 'Build failed'}
& $Dotnet build "$PSScriptRoot\Bridge\ICE.csproj" -c Release "-p:Hooks=$Hooks" | Where-Object { $_ -notmatch 'warning ' }
if($LASTEXITCODE){throw 'Identity bridge build failed'}
[void][Reflection.Assembly]::LoadFrom("$Hooks\Mono.Cecil.dll")
$a=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$Upstream\Perigee.dll")
$b=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$out\PerigeeCN.dll")
$c=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$PSScriptRoot\Bridge\bin\Release\net10.0-windows8.0\ICE.dll")
try {
    if(Compare-Object $a.MainModule.Resources.Name $b.MainModule.Resources.Name){throw 'Resource mismatch'}
    if($b.Name.Name -ne 'PerigeeCN' -or $b.Name.Version.ToString() -ne '2.0.1.7'){throw 'Unexpected build identity'}
    $manifest = Get-Content "$out\PerigeeCN.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    if($manifest.InternalName -ne 'PerigeeCN' -or $manifest.AssemblyVersion -ne $b.Name.Version.ToString()){throw 'Unexpected manifest identity'}
    if(!($b.MainModule.GetType('PerigeeCnBridge.Bridge')) -or (Test-Path "$out\ICE.dll")){throw 'Bridge must be embedded'}
    $plugins=@($b.MainModule.GetTypes()|Where-Object {$_.Interfaces.InterfaceType.FullName -contains 'Dalamud.Plugin.IDalamudPlugin'})
    if($plugins.Count -ne 1 -or $plugins[0].FullName -ne 'ICE.ICE'){throw 'Expected exactly one PG plugin entry point'}
    if(!($b.MainModule.GetType('ICE.CnFishing'))){throw 'Missing CN dispatch'}
    if(Test-Path "$out\Perigee.dll"){throw 'Original plugin in output'}
    foreach ($dep in Get-ChildItem $Upstream -Filter *.dll | Where-Object Name -ne Perigee.dll) {
        if ((Get-FileHash $dep.FullName).Hash -ne (Get-FileHash "$out\$($dep.Name)").Hash) {throw "Dependency mismatch: $dep"}
    }
    $bridgeManifest = Get-Content "$PSScriptRoot\Bridge\bin\Release\net10.0-windows8.0\ICE.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    if($c.Name.Name -ne 'ICE' -or $c.Name.Version.ToString() -ne '1.0.0.1' -or
       $bridgeManifest.InternalName -ne 'ICE' -or $bridgeManifest.Name -ne 'Perigee CN - ICE Bridge' -or
       $bridgeManifest.AssemblyVersion -ne $c.Name.Version.ToString()){throw 'Unexpected identity bridge'}
    Write-Host "PASS: $($b.Name.FullName), $($b.MainModule.Resources.Count) resources; dependency hashes match"
} finally { $a.Dispose(); $b.Dispose(); $c.Dispose() }
