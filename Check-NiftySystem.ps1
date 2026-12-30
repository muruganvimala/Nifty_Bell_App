param([switch]$Preflight,[ValidateSet('Historical','Replay','LiveObservation')][string]$Mode='Historical',
[string]$PythonRoot='D:\Personal\Project_tut\NiftyLightGBM_App')
. "$PSScriptRoot\NiftySystem.Common.ps1"
if($Preflight){
    & "$PSScriptRoot\Start-NiftySystem.ps1" -Mode $Mode -PythonRoot $PythonRoot -PreflightOnly
    return
}
$state=Read-NiftyState
if($state){$Mode=$state.Mode}
$V3Prospective=$state -and $state.Profile -like '*|V3'
foreach($port in 8000,8188,8190,8193,5193,4200){
    $owned=$state.Processes|Where-Object Port -eq $port
    $running=Test-NiftyService $port $Mode
    [pscustomobject]@{Port=$port;Healthy=$running;Owned=[bool]($owned -and (Get-NiftyIdentity $owned.Number) -eq $owned.Identity)}
}
try{Invoke-RestMethod $apiUrl -TimeoutSec 5|ConvertTo-Json -Depth 12}catch{Write-Host 'API STOPPED or UNAVAILABLE'}
