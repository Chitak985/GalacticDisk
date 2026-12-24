param(
    [string]$UnityEditor='C:\Program Files\Unity\Hub\Editor\2019.4.18f1\Editor\Unity.exe',
    [string]$HarnessPath=(Join-Path ([IO.Path]::GetTempPath()) ('GalacticDiskMergerChecks-'+[guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference='Stop'
$repoPath=Split-Path $PSScriptRoot -Parent
if(Test-Path -LiteralPath $HarnessPath){throw 'Choose a new, empty harness path.'}
$runtimePath=Join-Path $HarnessPath 'Assets\Runtime'
$checksPath=Join-Path $HarnessPath 'Assets\Checks'
$shaderPath=Join-Path $checksPath 'MergerDiagnostics'
$bundlePath=Join-Path $HarnessPath 'TestGame\GameData\GalacticDisk\Assets'
New-Item -ItemType Directory -Path $runtimePath,$checksPath,$shaderPath,$bundlePath,(Join-Path $HarnessPath 'Packages'),(Join-Path $HarnessPath 'ProjectSettings') | Out-Null
Get-ChildItem -LiteralPath (Join-Path $repoPath 'GalacticDiskDLL') -Filter '*.cs' | Copy-Item -Destination $runtimePath
Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | Copy-Item -Destination $checksPath
$fixturesPath=Join-Path $PSScriptRoot 'Fixtures\MergerSampling'
Get-ChildItem -LiteralPath $fixturesPath -Filter '*.txt' | Copy-Item -Destination $HarnessPath
Get-ChildItem -LiteralPath $fixturesPath -File | Where-Object {$_.Extension -in @('.shader','.cginc')} | Copy-Item -Destination $shaderPath
Copy-Item -LiteralPath (Join-Path $repoPath 'UnityAssets\Packages\manifest.json') -Destination (Join-Path $HarnessPath 'Packages\manifest.json')
Copy-Item -LiteralPath (Join-Path $repoPath 'UnityAssets\ProjectSettings\ProjectVersion.txt') -Destination (Join-Path $HarnessPath 'ProjectSettings\ProjectVersion.txt')
Copy-Item -LiteralPath (Join-Path $repoPath 'UnityAssets\ProjectSettings\ProjectSettings.asset') -Destination (Join-Path $HarnessPath 'ProjectSettings\ProjectSettings.asset')
Copy-Item -LiteralPath (Join-Path $repoPath 'GalacticDisk\Assets\galacticdisk-windows.bundle') -Destination $bundlePath
Copy-Item -LiteralPath (Join-Path $repoPath 'GalacticDisk\GalacticDisk.dll') -Destination (Join-Path $HarnessPath 'PackagedMod.bin')
$logPath=Join-Path $HarnessPath 'MergerSampling.log'
$process=Start-Process -FilePath $UnityEditor -ArgumentList @('-batchmode','-projectPath',('"'+$HarnessPath+'"'),'-executeMethod','MergerSamplingChecks.Begin','-force-d3d11','-logFile',('"'+$logPath+'"')) -WindowStyle Hidden -PassThru
$process.WaitForExit()
if($process.ExitCode -ne 0 -or (Get-Content -LiteralPath $logPath -Raw) -notmatch 'GALACTICDISK_MERGER_SAMPLING_PASSED'){throw ('Merger checks failed; see '+$logPath)}
Get-Content -LiteralPath (Join-Path $HarnessPath 'MergerSamplingVerification\Checks.txt')
Write-Output ('Comparison renders: '+(Join-Path $HarnessPath 'MergerSamplingVerification'))
