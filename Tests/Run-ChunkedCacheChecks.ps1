param(
    [string]$UnityEditor='C:\Program Files\Unity\Hub\Editor\2019.4.18f1\Editor\Unity.exe',
    [string]$HarnessPath=(Join-Path ([IO.Path]::GetTempPath()) ('GalacticDiskChunkChecks-'+[guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference='Stop'
$repoPath=Split-Path $PSScriptRoot -Parent
if(Test-Path -LiteralPath $HarnessPath){throw 'Choose a new, empty harness directory.'}
foreach($directory in @('Assets\Runtime','Assets\Checks','Packages','ProjectSettings')){New-Item -ItemType Directory -Path (Join-Path $HarnessPath $directory) -Force | Out-Null}
Get-ChildItem -LiteralPath (Join-Path $repoPath 'GalacticDiskDLL') -Filter '*.cs' -File | Copy-Item -Destination (Join-Path $HarnessPath 'Assets\Runtime')
Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Copy-Item -Destination (Join-Path $HarnessPath 'Assets\Checks')
Copy-Item -LiteralPath (Join-Path $repoPath 'UnityAssets\Packages\manifest.json') -Destination (Join-Path $HarnessPath 'Packages\manifest.json')
Copy-Item -LiteralPath (Join-Path $repoPath 'UnityAssets\ProjectSettings\ProjectVersion.txt') -Destination (Join-Path $HarnessPath 'ProjectSettings\ProjectVersion.txt')
$logPath=Join-Path $HarnessPath 'ChunkedCacheChecks.log'
$arguments=@('-batchmode','-nographics','-quit','-projectPath',('"'+$HarnessPath+'"'),'-executeMethod','ChunkedCacheChecks.Run','-logFile',('"'+$logPath+'"'))
$process=Start-Process -FilePath $UnityEditor -ArgumentList $arguments -WindowStyle Hidden -PassThru
$process.WaitForExit()
Select-String -LiteralPath $logPath -Pattern '^GALACTICDISK_.*PASSED|Exception:|error CS' | ForEach-Object {$_.Line}
if($process.ExitCode -ne 0){throw ('Chunked cache checks failed; see '+$logPath)}
Write-Output ('Verification artifacts: '+$HarnessPath)
