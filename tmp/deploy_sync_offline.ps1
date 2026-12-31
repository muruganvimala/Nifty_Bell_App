$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\NiftySystem.Common.ps1"
$state=Read-NiftyState
if(!$state -or $state.Mode -ne 'Historical'){throw 'Refusing to interrupt a non-Historical profile'}
$api=$state.Processes|Where-Object Port -eq 5193
if(!$api -or (Get-NiftyIdentity $api.Number) -ne $api.Identity){throw 'API ownership mismatch'}
$health=Invoke-RestMethod $apiUrl -TimeoutSec 15
if($health.mode -ne 'Historical' -or $health.bel.connection -ne 'STOPPED' -or $health.archive.writerStatus -ne 'DISABLED'){throw 'Collectors or archive are active'}
$stop=Join-Path $runtime ($state.Run+'.stop')
[IO.File]::WriteAllText($stop,'Offline sync integration reload')
$process=Get-Process -Id $api.Number
if(!$process.WaitForExit(60000)){throw 'API did not stop gracefully; no force kill'}
Move-Item -LiteralPath $stop -Destination (Join-Path $PSScriptRoot ('sync-stop-'+[guid]::NewGuid().ToString('N')+'.txt'))
& "$PSScriptRoot\..\Start-NiftySystem.ps1" -Mode Historical
if($LASTEXITCODE){throw 'Offline launcher failed'}
'API offline reload complete; provider collection not enabled.'
