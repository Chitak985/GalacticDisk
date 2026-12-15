param(
    [string]$UnityEditor = 'C:\Program Files\Unity\Hub\Editor\2019.4.18f1\Editor\Unity.exe',
    [string]$HarnessPath = (Join-Path ([IO.Path]::GetTempPath()) ('GalacticDiskChecks-' + [guid]::NewGuid().ToString('N'))),
    [switch]$PlayMode,
    [switch]$Scale,
    [switch]$CameraFrames,
    [switch]$Rings,
    [switch]$RingPlayMode,
    [switch]$Editor,
    [switch]$Distribution,
    [switch]$Particles,
    [switch]$ParticlePlayMode,
    [switch]$Opacity,
    [switch]$Ordering,
    [switch]$Performance,
    [switch]$AnalyticBulges,
    [switch]$DefinitionBenchmark,
    [switch]$SceneCache,
    [switch]$Distant,
    [switch]$MapRendering,
    [switch]$Singularity,
    [switch]$MissingBody,
    [switch]$RotationInheritance,
    [switch]$MainMenu,
    [switch]$RendererV2,
    [switch]$StarPlacement,
    [switch]$Mergers,
    [switch]$PhysicalV3,
    [switch]$PhysicalReference,
    [switch]$PhysicalStars,
    [switch]$PhysicalLocal,
    [switch]$PhysicalObservation,
    [switch]$PhysicalLighting,
    [switch]$PhysicalLightingPreview,
    [switch]$PhysicalSpectralPreview,
    [switch]$PhysicalCompactPreview,
    [switch]$PhysicalPersistence,
    [switch]$LegacyPersistence,
    [switch]$ParticlePersistence,
    [switch]$CachedSceneCache,
    [switch]$CacheChecksum,
    [switch]$OverlapLoading,
    [switch]$OverlapCacheFiles,
    [switch]$OverlapScene,
    [switch]$StagedLoading,
    [switch]$StagedScene,
    [switch]$StellarWorker,
    [switch]$ColdBakes,
    [switch]$ColdLoading,
    [switch]$TypedParsing,
    [switch]$TypedLoading,
    [switch]$BackgroundReader,
    [switch]$BackgroundLoading,
    [switch]$PhysicalMergers,
    [switch]$PhysicalMergerPreview,
    [switch]$PhysicalLocalPreview,
    [switch]$PhysicalStellarPreview,
    [string]$MilkyWayV2Path,
    [string]$LegacyBaselinePath,
    [string]$SingularityShaderBundle,
    [string]$DefinitionsRoot,
    [string]$ProductionAssembly
)
$ErrorActionPreference = 'Stop'
if (([int]$PlayMode.IsPresent + [int]$Scale.IsPresent + [int]$CameraFrames.IsPresent + [int]$Rings.IsPresent + [int]$RingPlayMode.IsPresent + [int]$Editor.IsPresent + [int]$Distribution.IsPresent + [int]$Particles.IsPresent + [int]$ParticlePlayMode.IsPresent + [int]$Opacity.IsPresent + [int]$Ordering.IsPresent + [int]$Performance.IsPresent + [int]$AnalyticBulges.IsPresent + [int]$DefinitionBenchmark.IsPresent + [int]$SceneCache.IsPresent + [int]$Distant.IsPresent + [int]$MapRendering.IsPresent + [int]$Singularity.IsPresent + [int]$MissingBody.IsPresent + [int]$RotationInheritance.IsPresent) -gt 1) { throw 'Run each check mode separately.' }
$repoRoot = Split-Path $PSScriptRoot -Parent
if(($PhysicalLighting -or $PhysicalLightingPreview) -and (([int]$PhysicalLighting.IsPresent+[int]$PhysicalLightingPreview.IsPresent -ne 1) -or ($PSBoundParameters.Keys | Where-Object {$_ -notin @('PhysicalLighting','PhysicalLightingPreview','UnityEditor','HarnessPath','ProductionAssembly')}).Count)){throw 'Run each check mode separately.'}
if(($OverlapLoading -or $OverlapCacheFiles -or $OverlapScene) -and (([int]$OverlapLoading.IsPresent+[int]$OverlapCacheFiles.IsPresent+[int]$OverlapScene.IsPresent -ne 1) -or ($PSBoundParameters.Keys | Where-Object {$_ -notin @('OverlapLoading','OverlapCacheFiles','OverlapScene','UnityEditor','HarnessPath')}).Count)){throw 'Run each check mode separately.'}
if(($StagedLoading -or $StagedScene) -and (([int]$StagedLoading.IsPresent+[int]$StagedScene.IsPresent -ne 1) -or ($PSBoundParameters.Keys | Where-Object {$_ -notin @('StagedLoading','StagedScene','UnityEditor','HarnessPath')}).Count)){throw 'Run each check mode separately.'}
if($StellarWorker -and ($PSBoundParameters.Keys | Where-Object {$_ -notin @('StellarWorker','UnityEditor','HarnessPath')}).Count){throw 'Run each check mode separately.'}
if(($ColdBakes -or $ColdLoading) -and (([int]$ColdBakes.IsPresent+[int]$ColdLoading.IsPresent -ne 1) -or ($PSBoundParameters.Keys | Where-Object {$_ -notin @('ColdBakes','ColdLoading','UnityEditor','HarnessPath')}).Count)){throw 'Run each check mode separately.'}
if(($TypedParsing -or $TypedLoading) -and (([int]$TypedParsing.IsPresent+[int]$TypedLoading.IsPresent -ne 1) -or ($PSBoundParameters.Keys | Where-Object {$_ -notin @('TypedParsing','TypedLoading','UnityEditor','HarnessPath')}).Count)){throw 'Run each check mode separately.'}
if(($BackgroundReader -or $BackgroundLoading) -and (($BackgroundReader -and $BackgroundLoading) -or ($PSBoundParameters.Keys | Where-Object {$_ -notin @('BackgroundReader','BackgroundLoading','UnityEditor','HarnessPath')}).Count)){throw 'Run each check mode separately.'}
if ($LegacyPersistence -and ($PSBoundParameters.Keys | Where-Object {$_ -notin @('LegacyPersistence','UnityEditor','HarnessPath')}).Count) { throw 'Run each check mode separately.' }
if (($ParticlePersistence -or $CachedSceneCache -or $CacheChecksum) -and ($PSBoundParameters.Keys | Where-Object {$_ -notin @('ParticlePersistence','CachedSceneCache','CacheChecksum','UnityEditor','HarnessPath')}).Count) { throw 'Run each check mode separately.' }
if (([int]$ParticlePersistence.IsPresent+[int]$CachedSceneCache.IsPresent+[int]$CacheChecksum.IsPresent) -gt 1) {throw 'Run each check mode separately.'}
if ($CachedSceneCache) {$SceneCache=$true}
if ($PhysicalPersistence -or $PhysicalMergers -or $PhysicalMergerPreview) {
    if(([int]$PhysicalPersistence.IsPresent + [int]$PhysicalMergers.IsPresent + [int]$PhysicalMergerPreview.IsPresent) -ne 1 -or $PhysicalV3 -or $PhysicalStars -or $PhysicalLocal -or $PhysicalObservation -or $PhysicalSpectralPreview -or $PhysicalCompactPreview){throw 'Run each check mode separately.'}
    $PhysicalV3=$true
}

if ($PhysicalObservation -or $PhysicalSpectralPreview -or $PhysicalCompactPreview) { if($PhysicalStars -or $PhysicalStellarPreview -or $PhysicalV3 -or $PhysicalReference -or $PhysicalLocal -or $PhysicalLocalPreview -or (([int]$PhysicalObservation.IsPresent + [int]$PhysicalSpectralPreview.IsPresent + [int]$PhysicalCompactPreview.IsPresent) -gt 1)){throw 'Run each check mode separately.'}; $PhysicalV3=$true }
if ($PhysicalLocal -or $PhysicalLocalPreview) { if($PhysicalStars -or $PhysicalStellarPreview -or $PhysicalV3 -or $PhysicalReference -or ($PhysicalLocal -and $PhysicalLocalPreview)){throw 'Run each check mode separately.'}; $PhysicalV3=$true }
if ($PhysicalStellarPreview) { if($PhysicalStars -or $PhysicalV3 -or $PhysicalReference){throw 'Run each check mode separately.'}; $PhysicalStars=$true }
if ($PhysicalStars) { if($PhysicalV3 -or $PhysicalReference){throw 'Run each check mode separately.'}; $PhysicalV3=$true }
if ($PhysicalReference) { if($PhysicalV3){throw 'Run each check mode separately.'}; $PhysicalV3=$true }
if ($PhysicalV3 -and ($PlayMode -or $Scale -or $CameraFrames -or $Rings -or $RingPlayMode -or $Editor -or $Distribution -or $Particles -or $ParticlePlayMode -or $Opacity -or $Ordering -or $Performance -or $AnalyticBulges -or $DefinitionBenchmark -or $SceneCache -or $Distant -or $MapRendering -or $Singularity -or $MissingBody -or $RotationInheritance -or $MainMenu -or $RendererV2 -or $StarPlacement -or $Mergers)) { throw 'Run each check mode separately.' }
if ($Mergers -and ($PlayMode -or $Scale -or $CameraFrames -or $Rings -or $RingPlayMode -or $Editor -or $Distribution -or $Particles -or $ParticlePlayMode -or $Opacity -or $Ordering -or $Performance -or $AnalyticBulges -or $DefinitionBenchmark -or $SceneCache -or $Distant -or $MapRendering -or $Singularity -or $MissingBody -or $RotationInheritance -or $MainMenu -or $RendererV2 -or $StarPlacement)) { throw 'Run each check mode separately.' }
if ($StarPlacement -and ($PlayMode -or $Scale -or $CameraFrames -or $Rings -or $RingPlayMode -or $Editor -or $Distribution -or $Particles -or $ParticlePlayMode -or $Opacity -or $Ordering -or $Performance -or $AnalyticBulges -or $DefinitionBenchmark -or $SceneCache -or $Distant -or $MapRendering -or $Singularity -or $MissingBody -or $RotationInheritance -or $MainMenu -or $RendererV2)) { throw 'Run each check mode separately.' }
if ($RendererV2 -and ($PlayMode -or $Scale -or $CameraFrames -or $Rings -or $RingPlayMode -or $Editor -or $Distribution -or $Particles -or $ParticlePlayMode -or $Opacity -or $Ordering -or $Performance -or $AnalyticBulges -or $DefinitionBenchmark -or $SceneCache -or $Distant -or $MapRendering -or $Singularity -or $MissingBody -or $RotationInheritance -or $MainMenu)) { throw 'Run each check mode separately.' }
if ($MainMenu -and ($PlayMode -or $Scale -or $CameraFrames -or $Rings -or $RingPlayMode -or $Editor -or $Distribution -or $Particles -or $ParticlePlayMode -or $Opacity -or $Ordering -or $Performance -or $AnalyticBulges -or $DefinitionBenchmark -or $SceneCache -or $Distant -or $MapRendering -or $Singularity -or $MissingBody -or $RotationInheritance)) { throw 'Run each check mode separately.' }
if (Test-Path -LiteralPath $HarnessPath) { throw 'Choose a new, empty harness directory.' }
foreach ($directory in @('Assets\Runtime','Assets\Checks','Packages','ProjectSettings','TestGame\GameData\GalacticDisk\Assets')) {
    New-Item -ItemType Directory -Path (Join-Path $HarnessPath $directory) -Force | Out-Null
}
foreach ($source in Get-ChildItem -LiteralPath (Join-Path $repoRoot 'GalacticDiskDLL') -Filter '*.cs') {
    Copy-Item -LiteralPath $source.FullName -Destination (Join-Path $HarnessPath 'Assets\Runtime')
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'KspStubs.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PhysicalLightingChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleMilkyWayV3Lighting.txt') -Destination (Join-Path $HarnessPath 'MilkyWayV3Lighting.txt')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'IntegrationChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PlayModeChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ScaleChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CameraFrameChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RingChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EditorChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MainMenuChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'RendererVersionChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'V2PerformanceChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'StarPlacementChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'MergerChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PhysicalRendererChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PhysicalStellarChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PhysicalLocalChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PhysicalObservationChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PhysicalPersistenceChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LegacyPersistenceChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LegacyCacheBenchmark.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ParticlePersistenceChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ParticleCacheBenchmark.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'CacheChecksumChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'OverlapLoadingChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'StagedLoadingChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'StellarWorkerChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ColdBakeChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'TypedLoadingChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BackgroundReaderChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BackgroundLoadingChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'BackgroundLoadingBenchmark.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'TypedVolumeBenchmark.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'PhysicalMergerChecks.cs') -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleV3Merger.txt') -Destination (Join-Path $HarnessPath 'V3MergerExample.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleMilkyWayV3Spectral.txt') -Destination (Join-Path $HarnessPath 'MilkyWayV3Spectral.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleCompactHostV3.txt') -Destination (Join-Path $HarnessPath 'CompactHostV3.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleMilkyWayV3LocalISM.txt') -Destination (Join-Path $HarnessPath 'MilkyWayV3LocalISM.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\Data') -Destination (Join-Path $HarnessPath 'TestGame\GameData\GalacticDisk') -Recurse
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleMilkyWayV3.txt') -Destination (Join-Path $HarnessPath 'MilkyWayV3.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleMilkyWayV3Stellar.txt') -Destination (Join-Path $HarnessPath 'MilkyWayV3Stellar.txt')
if ($PhysicalV3 -and $MilkyWayV2Path) {
    $originalVisual = [regex]::Match([IO.File]::ReadAllText($MilkyWayV2Path),'(?ms)^\s*GalacticDiskDefinition\s*\{[^{}]*\}')
    if (-not $originalVisual.Success) { throw 'MilkyWayV2Path must contain a legacy GalacticDiskDefinition.' }
    [IO.File]::WriteAllText((Join-Path $HarnessPath 'MilkyWayV2.txt'),$originalVisual.Value)
}
if ($RendererV2) {
    if (-not $LegacyBaselinePath -or -not (Test-Path -LiteralPath (Join-Path $LegacyBaselinePath 'DensityAndStars.txt'))) { throw 'Specify -LegacyBaselinePath containing captures from RendererVersionChecks.Baseline.' }
    Copy-Item -LiteralPath $LegacyBaselinePath -Destination (Join-Path $HarnessPath 'RendererV2Baseline') -Recurse
}
foreach ($check in @('DistributionChecks.cs','ParticleRenderingChecks.cs','ParticlePlayModeChecks.cs','OpacityChecks.cs','OrderingChecks.cs','PerformanceChecks.cs','AnalyticBulgeChecks.cs','DefinitionBenchmarkChecks.cs','SceneCacheChecks.cs','DistantGalaxyChecks.cs','MapRenderingChecks.cs','SingularityCompatibilityChecks.cs','MissingBodyChecks.cs','RotationInheritanceChecks.cs')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $check) -Destination (Join-Path $HarnessPath 'Assets\Checks')
}
if ($Distribution) {
    if (-not $ProductionAssembly) { $ProductionAssembly = Join-Path $repoRoot 'GalacticDisk\GalacticDisk.dll' }
    Copy-Item -LiteralPath $ProductionAssembly -Destination (Join-Path $HarnessPath 'PackagedMod.bin')
}
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleRingConfig.txt') -Destination (Join-Path $HarnessPath 'RingExample.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\ExampleMerger.txt') -Destination (Join-Path $HarnessPath 'MergerExample.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'UnityAssets\Packages\manifest.json') -Destination (Join-Path $HarnessPath 'Packages\manifest.json')
Copy-Item -LiteralPath (Join-Path $repoRoot 'UnityAssets\ProjectSettings\ProjectVersion.txt') -Destination (Join-Path $HarnessPath 'ProjectSettings\ProjectVersion.txt')
Copy-Item -LiteralPath (Join-Path $repoRoot 'GalacticDisk\Assets\galacticdisk-windows.bundle') -Destination (Join-Path $HarnessPath 'TestGame\GameData\GalacticDisk\Assets')
if ($DefinitionBenchmark) {
    if (-not $DefinitionsRoot -or -not (Test-Path -LiteralPath $DefinitionsRoot -PathType Container)) { throw 'Specify -DefinitionsRoot with the read-only config directory to benchmark.' }
    $snapshot = [Text.StringBuilder]::new()
    foreach ($file in Get-ChildItem -LiteralPath $DefinitionsRoot -Filter '*.cfg' -File -Recurse) {
        foreach ($match in [regex]::Matches([IO.File]::ReadAllText($file.FullName),'(?ms)^\s*(GalacticDiskDefinition|GalacticDiskRingDefinition)\s*\{[^{}]*\}')) { [void]$snapshot.AppendLine($match.Value) }
    }
    [IO.File]::WriteAllText((Join-Path $HarnessPath 'DefinitionBenchmark.cfg'),$snapshot.ToString())
}
if ($Singularity) {
    if (-not $SingularityShaderBundle -or -not (Test-Path -LiteralPath $SingularityShaderBundle -PathType Leaf)) { throw 'Specify -SingularityShaderBundle with the installed Singularity Windows shader bundle.' }
    Copy-Item -LiteralPath $SingularityShaderBundle -Destination (Join-Path $HarnessPath 'SingularityShaders.bin')
}
$logPath = Join-Path $HarnessPath 'unity-checks.log'
$entry = if ($RotationInheritance) { 'RotationInheritanceChecks.Run' } elseif ($MissingBody) { 'MissingBodyChecks.Run' } elseif ($Singularity) { 'SingularityCompatibilityChecks.Run' } elseif ($MapRendering) { 'MapRenderingChecks.Run' } elseif ($Distant) { 'DistantGalaxyChecks.Run' } elseif ($SceneCache) { 'SceneCacheChecks.Begin' } elseif ($AnalyticBulges) { 'AnalyticBulgeChecks.Run' } elseif ($DefinitionBenchmark) { 'DefinitionBenchmarkChecks.Run' } elseif ($Performance) { 'PerformanceChecks.Run' } elseif ($Ordering) { 'OrderingChecks.Run' } elseif ($Opacity) { 'OpacityChecks.Run' } elseif ($Distribution) { 'DistributionChecks.Run' } elseif ($Particles) { 'ParticleRenderingChecks.Run' } elseif ($ParticlePlayMode) { 'ParticlePlayModeChecks.Begin' } elseif ($Editor) { 'EditorChecks.Run' } elseif ($PlayMode) { 'PlayModeChecks.Begin' } elseif ($RingPlayMode) { 'PlayModeChecks.BeginRing' } elseif ($Rings) { 'RingChecks.Run' } elseif ($Scale) { 'ScaleChecks.Diagnose' } elseif ($CameraFrames) { 'CameraFrameChecks.Run' } else { 'IntegrationChecks.Run' }
if ($MainMenu) { $entry = 'MainMenuChecks.Begin' }
if ($RendererV2) { $entry = 'RendererVersionChecks.Run' }
if ($StarPlacement) { $entry = 'StarPlacementChecks.Run' }
if ($Mergers) { $entry = 'MergerChecks.Begin' }
if ($PhysicalV3) { $entry = 'PhysicalRendererChecks.Run' }
if ($PhysicalReference) { $entry = 'PhysicalRendererChecks.Convergence' }
if ($PhysicalStars) { $entry = 'PhysicalStellarChecks.Run' }
if ($PhysicalStellarPreview) { $entry = 'PhysicalStellarChecks.Preview' }
if ($PhysicalLocal) { $entry = 'PhysicalLocalChecks.Run' }
if ($PhysicalLocalPreview) { $entry = 'PhysicalStellarChecks.LocalPreview' }
if ($PhysicalObservation) { $entry = 'PhysicalObservationChecks.Run' }
if ($PhysicalLighting) { $entry = 'PhysicalLightingChecks.Run' }
if ($PhysicalLightingPreview) { $entry = 'PhysicalLightingChecks.Preview' }
if ($PhysicalSpectralPreview) { $entry = 'PhysicalStellarChecks.SpectralPreview' }
if ($PhysicalCompactPreview) { $entry = 'PhysicalObservationChecks.CompactPreview' }
if ($PhysicalPersistence) { $entry = 'PhysicalPersistenceChecks.Run' }
if ($PhysicalMergers) { $entry = 'PhysicalMergerChecks.Begin' }
if ($PhysicalMergerPreview) { $entry = 'PhysicalMergerChecks.BeginPreview' }
if ($LegacyPersistence) { $entry = 'LegacyPersistenceChecks.Run' }
if ($ParticlePersistence) { $entry = 'ParticlePersistenceChecks.Run' }
if ($CachedSceneCache) { $entry = 'SceneCacheChecks.BeginCached' }
if ($CacheChecksum) { $entry = 'CacheChecksumChecks.Run' }
if ($OverlapLoading) { $entry = 'OverlapLoadingChecks.Run' }
if ($OverlapCacheFiles) { $entry = 'StagedLoadingChecks.RunOverlap' }
if ($OverlapScene) { $entry = 'BackgroundLoadingChecks.BeginOverlap' }
if ($StagedLoading) { $entry = 'StagedLoadingChecks.Run' }
if ($StagedScene) { $entry = 'BackgroundLoadingChecks.BeginStaged' }
if ($StellarWorker) { $entry = 'StellarWorkerChecks.Run' }
if ($ColdBakes) { $entry = 'ColdBakeChecks.Run' }
if ($ColdLoading) { $entry = 'BackgroundLoadingChecks.BeginCold' }
if ($TypedParsing) { $entry = 'TypedLoadingChecks.Run' }
if ($TypedLoading) { $entry = 'BackgroundLoadingChecks.BeginTyped' }
if ($BackgroundReader) { $entry = 'BackgroundReaderChecks.Run' }
if ($BackgroundLoading) { $entry = 'BackgroundLoadingChecks.Begin' }
$arguments = @('-batchmode','-projectPath',('"' + $HarnessPath + '"'),'-executeMethod',$entry,'-force-d3d11','-logFile',('"' + $logPath + '"'))
if (-not ($PlayMode -or $RingPlayMode -or $ParticlePlayMode -or $SceneCache -or $MainMenu -or $Mergers -or $PhysicalMergers -or $PhysicalMergerPreview -or $BackgroundLoading -or $TypedLoading -or $ColdLoading -or $StagedScene -or $OverlapScene)) { $arguments += '-quit' }
$unityProcess = Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
$unityProcess.WaitForExit()
if (($PhysicalPersistence -or $LegacyPersistence -or $ParticlePersistence) -and $unityProcess.ExitCode -eq 0) {
    $warmEntry = if ($ParticlePersistence) {'ParticlePersistenceChecks.WarmProcess'} elseif ($LegacyPersistence) {'LegacyPersistenceChecks.WarmProcess'} else {'PhysicalPersistenceChecks.WarmProcess'}
    $warmArguments = @('-batchmode','-quit','-projectPath',('"' + $HarnessPath + '"'),'-executeMethod',$warmEntry,'-force-d3d11','-logFile',('"' + (Join-Path $HarnessPath 'warm-process.log') + '"'))
    $warmProcess = Start-Process -FilePath $UnityEditor -ArgumentList $warmArguments -WindowStyle Hidden -PassThru
    $warmProcess.WaitForExit()
    if($warmProcess.ExitCode -ne 0){throw 'Fresh-process persistent cache check failed.'}
}
Write-Output "Harness: $HarnessPath"
Write-Output "Log: $logPath"
if ($unityProcess.ExitCode -ne 0) { throw "Unity checks failed with exit code $($unityProcess.ExitCode). See $logPath" }
$report = if ($RotationInheritance) { 'RotationVerification\Rotation.txt' } elseif ($MissingBody) { 'MissingBodyVerification\MissingBody.txt' } elseif ($Singularity) { 'SingularityVerification\Singularity.txt' } elseif ($MapRendering) { 'MapRenderingVerification\MapRendering.txt' } elseif ($Distant) { 'DistantVerification\Distant.txt' } elseif ($SceneCache) { 'SceneCacheVerification\SceneCache.txt' } elseif ($AnalyticBulges) { 'AnalyticVerification\Analytic.txt' } elseif ($DefinitionBenchmark) { 'DefinitionVerification\Definitions.txt' } elseif ($Performance) { 'PerformanceVerification\Performance.txt' } elseif ($Ordering) { 'OrderingVerification\Ordering.txt' } elseif ($Opacity) { 'OpacityVerification\Opacity.txt' } elseif ($Distribution) { 'DistributionVerification\Distribution.txt' } elseif ($Particles) { 'ParticleVerification\Particles.txt' } elseif ($ParticlePlayMode) { 'ParticleVerification\ParticlePlayMode.txt' } elseif ($Editor) { 'EditorVerification\Editor.txt' } elseif ($PlayMode) { 'Verification\PlayMode.txt' } elseif ($RingPlayMode) { 'Verification\RingPlayMode.txt' } elseif ($Rings) { 'RingVerification\Rings.txt' } elseif ($Scale) { 'ScaleVerification\ScaleChecks.txt' } elseif ($CameraFrames) { 'FrameVerification\CameraFrames.txt' } else { 'Verification\Integration.txt' }
if ($MainMenu) { $report = 'MainMenuVerification\MainMenu.txt' }
if ($RendererV2) { $report = 'RendererV2Verification\RendererV2.txt' }
if ($StarPlacement) { $report = 'StarPlacementVerification\StarPlacement.txt' }
if ($Mergers) { $report = 'MergerVerification\Merger.txt' }
if ($PhysicalV3) { $report = 'PhysicalVerification\Physical.txt' }
if ($PhysicalReference) { $report = 'PhysicalVerification\Convergence.txt' }
if ($PhysicalStars) { $report = 'PhysicalStellarVerification\Stellar.txt' }
if ($PhysicalStellarPreview) { $report = 'PhysicalStellarVerification\Preview.txt' }
if ($PhysicalLocal) { $report = 'PhysicalLocalVerification\Local.txt' }
if ($PhysicalLocalPreview) { $report = 'PhysicalLocalVerification\Preview.txt' }
if ($PhysicalObservation) { $report = 'PhysicalObservationVerification\Observation.txt' }
if ($PhysicalLighting) { $report = 'PhysicalLightingVerification\Lighting.txt' }
if ($PhysicalLightingPreview) { $report = 'PhysicalLightingVerification\Preview.txt' }
if ($PhysicalSpectralPreview) { $report = 'PhysicalObservationVerification\Preview.txt' }
if ($PhysicalCompactPreview) { $report = 'PhysicalObservationVerification\Compact.txt' }
if ($PhysicalPersistence) { $report = 'PhysicalPersistenceVerification\Persistence.txt' }
if ($PhysicalMergers) { $report = 'PhysicalMergerVerification\Merger.txt' }
if ($PhysicalMergerPreview) { $report = 'PhysicalMergerVerification\Preview.txt' }
if ($LegacyPersistence) { $report = 'LegacyPersistenceVerification\Legacy.txt' }
if ($ParticlePersistence) { $report = 'ParticlePersistenceVerification\Particles.txt' }
if ($CachedSceneCache) { $report = 'SceneCacheVerification\SceneCachedLegacy.txt' }
if ($CacheChecksum) { $report = 'ParticlePersistenceVerification\Checksum.txt' }
if ($OverlapLoading) { $report = 'BackgroundLoadingVerification\OverlapLoading.txt' }
if ($OverlapCacheFiles) { $report = 'BackgroundLoadingVerification\OverlapCacheFiles.txt' }
if ($OverlapScene) { $report = 'BackgroundLoadingVerification\OverlapScene.txt' }
if ($StagedLoading) { $report = 'BackgroundLoadingVerification\StagedLoading.txt' }
if ($StagedScene) { $report = 'BackgroundLoadingVerification\StagedScene.txt' }
if ($StellarWorker) { $report = 'BackgroundLoadingVerification\StellarWorker.txt' }
if ($ColdBakes) { $report = 'BackgroundLoadingVerification\ColdBakes.txt' }
if ($ColdLoading) { $report = 'BackgroundLoadingVerification\ColdLoading.txt' }
if ($TypedParsing) { $report = 'BackgroundLoadingVerification\TypedReader.txt' }
if ($TypedLoading) { $report = 'BackgroundLoadingVerification\TypedLoading.txt' }
if ($BackgroundReader) { $report = 'BackgroundLoadingVerification\Reader.txt' }
if ($BackgroundLoading) { $report = 'BackgroundLoadingVerification\Loading.txt' }
Get-Content -LiteralPath (Join-Path $HarnessPath $report)
