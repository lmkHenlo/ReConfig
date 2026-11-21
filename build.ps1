<#
  Builds ReConfig.dll without the .NET SDK, using the C# compiler that ships with PowerShell 7, and optionally
  copies it into a BepInEx plugins folder and packs the Thunderstore package.

  ReConfig is compiled against the oldest libraries it supports, so the one DLL runs in every BepInEx 5 (Mono) game
  from Unity 2017.4 on, on the .NET 3.5 runtime and the .NET 4.x runtime alike:
    - Microsoft's .NET Framework 3.5 reference assemblies (NuGet: Microsoft.NETFramework.ReferenceAssemblies.net35)
    - Unity 2018.4's reference modules (NuGet: UnityEngine.Modules 2018.4.36, lib/net35)
    - BepInEx 5's core folder (BepInEx.dll, 0Harmony.dll)
  The two NuGet packages are downloaded once into build/refs. Pass -ReferenceDir to use a folder you filled yourself
  instead (mscorlib.dll, System.dll, System.Core.dll and the UnityEngine*.dll modules, in any subfolders).
  Building against a newer game's own Managed folder would tie the DLL to that game's .NET and Unity versions.

  Requirements: PowerShell 7 (pwsh), BepInEx 5's core folder, and an internet connection for the first build.

  The fonts in plugin/res (ProggyClean and Fork Awesome) are embedded in the DLL.

  Examples:
    pwsh ./build.ps1 -BepInExCore "$env:APPDATA\r2modmanPlus-local\SuperBattleGolf\profiles\Default\BepInEx\core"
    pwsh ./build.ps1 -BepInExCore "<profile>\BepInEx\core" -InstallTo "<profile>\BepInEx\plugins"
    pwsh ./build.ps1 -BepInExCore "<...>\BepInEx\core" -Package
      (writes build/lmkHenlo-ReConfig-<version>.zip: manifest.json, README.md, icon.png, ReConfig.dll,
       LICENSE, THIRD-PARTY-NOTICES.md and CHANGELOG.md)
    pwsh ./build.ps1 -BepInExCore "<...>\BepInEx\core" -Package -BepInExPack "<Owner>-<PackName>-<version>" -PackageLabel <game>
      (the same package with another community's BepInEx pack as its dependency, copied from that community's
       BepInExPack page on Thunderstore: build/lmkHenlo-ReConfig-<version>-<game>.zip)
#>
param(
    [string]$BepInExCore = "",
    [string]$GameDir = "C:\Program Files (x86)\Steam\steamapps\common\Super Battle Golf",
    [string]$ReferenceDir = "",
    [string]$OutDir = (Join-Path $PSScriptRoot "build/plugins"),
    [string]$InstallTo = "",
    [switch]$Package,
    [string]$BepInExPack = "",
    [string]$PackageLabel = ""
)
$ErrorActionPreference = 'Stop'

if (-not $BepInExCore) { $BepInExCore = Join-Path $GameDir "BepInEx/core" }
foreach ($dll in 'BepInEx.dll', '0Harmony.dll') {
    if (-not (Test-Path (Join-Path $BepInExCore $dll))) { throw "$dll not found in '$BepInExCore'. Pass -BepInExCore (e.g. your r2modman profile's BepInEx/core folder)." }
}

# ---- Reference libraries ------------------------------------------------------------------------------
function Get-NuGetPackage([string]$Id, [string]$Version, [string[]]$Urls) {
    $dir = Join-Path $PSScriptRoot "build/refs/$Id.$Version"
    if (Test-Path (Join-Path $dir '.complete')) { return $dir }
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    # Expand-Archive wants a .zip extension; a .nupkg is a zip.
    $zip = Join-Path $dir 'package.zip'
    $ok = $false
    foreach ($url in $Urls) {
        try {
            Write-Host "Downloading $Id $Version from $url"
            Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
            $ok = $true
            break
        }
        catch { Write-Host "  failed: $($_.Exception.Message)" }
    }
    if (-not $ok) { throw "Couldn't download $Id $Version. Download it by hand and pass -ReferenceDir (see the comment at the top of build.ps1)." }
    Expand-Archive -Path $zip -DestinationPath $dir -Force
    Remove-Item $zip
    New-Item -ItemType File -Path (Join-Path $dir '.complete') | Out-Null
    return $dir
}

function Find-One([string]$Root, [string]$Name, [string[]]$Prefer) {
    $all = @(Get-ChildItem $Root -Recurse -Filter $Name -File)
    foreach ($p in $Prefer) {
        $hit = $all | Where-Object { $_.FullName -match $p } | Select-Object -First 1
        if ($hit) { return $hit.FullName }
    }
    if ($all.Count -gt 0) { return $all[0].FullName }
    throw "$Name not found under '$Root'."
}

if ($ReferenceDir) {
    $bclRoot = $ReferenceDir
    $unityFiles = @(Get-ChildItem $ReferenceDir -Recurse -Filter 'UnityEngine*.dll' -File | ForEach-Object FullName)
}
else {
    $bclRoot = Get-NuGetPackage 'Microsoft.NETFramework.ReferenceAssemblies.net35' '1.0.3' @(
        'https://www.nuget.org/api/v2/package/Microsoft.NETFramework.ReferenceAssemblies.net35/1.0.3')
    $unityRoot = Get-NuGetPackage 'UnityEngine.Modules' '2018.4.36' @(
        'https://nuget.bepinex.dev/v3/package/unityengine.modules/2018.4.36/unityengine.modules.2018.4.36.nupkg',
        'https://www.nuget.org/api/v2/package/UnityEngine.Modules/2018.4.36')
    $unityLib = Join-Path $unityRoot 'lib/net35'
    if (-not (Test-Path $unityLib)) { throw "lib/net35 not found in UnityEngine.Modules 2018.4.36." }
    $unityFiles = @(Get-ChildItem $unityLib -Filter 'UnityEngine*.dll' -File | ForEach-Object FullName)
}
# .NET 3.5 is .NET 2.0's libraries plus additions (System.Core): prefer the v3.5 folder, then v2.0.
$bclFiles = @('mscorlib.dll', 'System.dll', 'System.Core.dll' | ForEach-Object { Find-One $bclRoot $_ @('v3\.5', 'v2\.0') })
if ($unityFiles.Count -eq 0) { throw "No UnityEngine*.dll reference modules found." }

$pwshDir = Split-Path ([System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName)
$roslyn = Join-Path $pwshDir 'Microsoft.CodeAnalysis.CSharp.dll'
if (-not (Test-Path $roslyn)) { throw "Run this with PowerShell 7 (pwsh), which includes the C# compiler." }
Add-Type -Path (Join-Path $pwshDir 'Microsoft.CodeAnalysis.dll')
Add-Type -Path $roslyn

$refFiles = $bclFiles + $unityFiles + @((Join-Path $BepInExCore 'BepInEx.dll'), (Join-Path $BepInExCore '0Harmony.dll'))
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($refFiles | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })

$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp9)
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opts = $opts.WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).
              WithNullableContextOptions([Microsoft.CodeAnalysis.NullableContextOptions]::Disable).
              WithDeterministic($true)

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$name = 'ReConfig'
$files = @(Get-ChildItem -Recurse -Filter *.cs (Join-Path $PSScriptRoot 'plugin/src') | ForEach-Object FullName)
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@($files | ForEach-Object {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($_), $parse, $_) })
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create($name, $trees, $refs, $opts)

# Embedded fonts, under the names FontLoader.cs looks for.
$resources = [System.Collections.Generic.List[Microsoft.CodeAnalysis.ResourceDescription]]::new()
$openRead = [IO.File].GetMethod('OpenRead', [type[]]@([string]))
foreach ($font in @('ProggyClean.ttf', 'forkawesome-webfont.ttf')) {
    $path = (Resolve-Path (Join-Path $PSScriptRoot "plugin/res/$font")).Path
    # File.OpenRead bound to the path (a plain .NET delegate, so Roslyn can call it on any thread).
    $provider = [Delegate]::CreateDelegate([Func[IO.Stream]], $path, $openRead)
    $resources.Add([Microsoft.CodeAnalysis.ResourceDescription]::new("ReConfig.$font", $provider, $true))
}

$out = Join-Path $OutDir "$name.dll"
$fs = [IO.File]::Create($out)
try { $res = $comp.Emit($fs, $null, $null, $null, $resources) } finally { $fs.Dispose() }

# CS1701: assembly version unification (normal when BepInEx and Unity's modules were built against other versions).
$diags = @($res.Diagnostics | Where-Object { $_.Severity -ge [Microsoft.CodeAnalysis.DiagnosticSeverity]::Warning -and $_.Id -ne 'CS1701' })
$diags | ForEach-Object { Write-Host $_.ToString() }
if (-not $res.Success) { Remove-Item $out -ErrorAction SilentlyContinue; throw "$name failed to build." }
Write-Host "Built $out"

if ($InstallTo) {
    $dest = Join-Path $InstallTo $name
    New-Item -ItemType Directory -Force -Path $dest | Out-Null
    Copy-Item $out $dest -Force
    Write-Host "Installed $name to $dest"
}

# ---- Thunderstore package ------------------------------------------------------------------------
if ($Package) {
    $store = Join-Path $PSScriptRoot 'thunderstore'
    $manifest = Get-Content (Join-Path $store 'manifest.json') -Raw | ConvertFrom-Json
    $version = $manifest.version_number
    # The manifest, the plugin and the assembly must all say the same version.
    $pluginVersion = [regex]::Match((Get-Content (Join-Path $PSScriptRoot 'plugin/src/Plugin.cs') -Raw), 'Version = "([^"]+)"').Groups[1].Value
    if ($pluginVersion -ne $version) { throw "Version mismatch: thunderstore/manifest.json says $version, Plugin.cs says $pluginVersion." }

    $staging = Join-Path ([IO.Path]::GetTempPath()) "ReConfig-package-$version"
    if (Test-Path $staging) { Remove-Item $staging -Recurse -Force }
    New-Item -ItemType Directory -Path $staging | Out-Null
    Copy-Item (Join-Path $store 'manifest.json'), (Join-Path $store 'README.md'), (Join-Path $store 'icon.png') $staging
    if ($BepInExPack) {
        # Another game community: same package, that community's BepInEx pack as the dependency.
        $manifest.dependencies = @($BepInExPack)
        $manifest | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $staging 'manifest.json') -Encoding utf8NoBOM
    }
    $changelog = Join-Path $PSScriptRoot 'CHANGELOG.md'
    if (Test-Path $changelog) { Copy-Item $changelog $staging }
    Copy-Item $out $staging
    Copy-Item (Join-Path $PSScriptRoot 'LICENSE'), (Join-Path $PSScriptRoot 'THIRD-PARTY-NOTICES.md') $staging

    $suffix = if ($PackageLabel) { "-$PackageLabel" } else { "" }
    $zip = Join-Path (Split-Path $OutDir) "$($manifest.author)-$($manifest.name)-$version$suffix.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Compress-Archive -Path (Join-Path $staging '*') -DestinationPath $zip
    Remove-Item $staging -Recurse -Force
    Write-Host "Packed $zip"
}
