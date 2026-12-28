# One operator-approved date per invocation. Never infers permission from credentials.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d{4}-\d{2}-\d{2}$')][string]$RegularSession,
    [switch]$EntitlementsConfirmed,[switch]$ArchiveApproved,[switch]$PersistenceApproved,
    [switch]$Futures,[switch]$Options,[switch]$Schedule,[switch]$PlanOnly
)
. "$PSScriptRoot\NiftySystem.Common.ps1"
$day=[datetime]::ParseExact($RegularSession,'yyyy-MM-dd',[cultureinfo]::InvariantCulture)
$zone=[TimeZoneInfo]::FindSystemTimeZoneById('India Standard Time')
$start=[TimeZoneInfo]::ConvertTimeToUtc($day.AddHours(8).AddMinutes(55),$zone)
$calendar=Get-Content -Raw -LiteralPath "$PSScriptRoot\backend\NiftyPrediction.Application\nse-sessions.json" | ConvertFrom-Json
$kind=$calendar.days.$RegularSession
if($kind -notin @('regular','cas1','cas2')){throw 'Unverified, closed or special date. Regular sessions only.'}
$hours=$calendar.hours.$kind
$end=if($Futures -or $Options){$hours.derivatives}else{$hours.index}
$close=$start.AddMinutes($end-535+2)
$pythonRoot='D:\Personal\Project_tut\NiftyLightGBM_App'
$archive='D:\MarketDataArchive'
$reports=Join-Path $runtime 'reports'
$name="BEL-Research-$RegularSession"
if($PlanOnly){
    [pscustomobject]@{Task=$name;ScheduledUtc=$start;ShutdownUtc=$close;ArchiveExists=(Test-Path -LiteralPath $archive -PathType Container);Mode='PLAN_ONLY'}
    return
}
if(!$EntitlementsConfirmed -or !$ArchiveApproved -or !$PersistenceApproved){
    throw 'Confirm market data entitlements and permissions for depth, selected feeds, SQL, archive and reports'
}
if(!(Test-Path -LiteralPath $archive -PathType Container)){throw 'Provision authorized archive first'}
if($Schedule){
    if($start -le [datetime]::UtcNow){throw 'Choose a future approved session'}
    $argsText='-NoProfile -NonInteractive -WindowStyle Hidden -File "'+$PSCommandPath+'" -RegularSession '+$RegularSession+' -EntitlementsConfirmed -PersistenceApproved -ArchiveApproved'
    if($Futures){$argsText+=' -Futures'}
    if($Options){$argsText+=' -Options'}
    $action=New-ScheduledTaskAction -Execute "$PSHOME\powershell.exe" -Argument $argsText -WorkingDirectory $PSScriptRoot
    $trigger=New-ScheduledTaskTrigger -Once -At $start.ToLocalTime()
    $settings=New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Hours 8) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -RunLevel Limited
    return
}
if([datetime]::UtcNow -lt $start -or [datetime]::UtcNow -ge $start.AddMinutes(20)){throw 'Only 08:55 to before 09:15 IST on the approved date'}
if(Read-NiftyState){throw 'Existing launcher state. Check ownership before observation.'}
$null=New-Item -ItemType Directory -Force -Path $reports
$log=Join-Path $reports ($name+'.jsonl')
function Write-BelCheckpoint($Stage,$Stats=$null){
    [ordered]@{utc=[datetime]::UtcNow.ToString('o');stage=$Stage;metrics=$Stats} |
        ConvertTo-Json -Depth 8 -Compress |Add-Content -LiteralPath $log -Encoding UTF8
}
Write-BelCheckpoint 'STARTING'
try{
    & "$PSScriptRoot\Start-NiftySystem.ps1" -Mode LiveObservation -RegularSession $RegularSession -PersistenceApproved -Depth -ArchiveApproved -Prospective -Futures:$Futures -Options:$Options -StopAllAtClose
    $run=Read-NiftyState
    $api=$run.Processes|Where-Object Port -eq 5193
    if(!$api -or !$api.Identity){throw 'No owned API'}
    while((Get-NiftyIdentity $api.Number) -eq $api.Identity){
        if([datetime]::UtcNow -gt $close.AddMinutes(10)){
            Write-BelCheckpoint 'DRAIN_TIMEOUT'
            if((Read-NiftyState).Run -eq $run.Run){& "$PSScriptRoot\Stop-NiftySystem.ps1"}
            throw 'Deadline exceeded'
        }
        try{
            $s=Invoke-RestMethod $apiUrl -TimeoutSec 6 -MaximumRedirection 0
            Write-BelCheckpoint 'SAMPLE' ($s|Select-Object state,checkedUtc,cpuPercent,memoryBytes,research,featureDrops,archive,sql,python,signalR,predictionFailures)
        }catch{Write-BelCheckpoint 'HEALTH_UNAVAILABLE'}
        Start-Sleep -Seconds 30
    }
    if([datetime]::UtcNow -lt $close){throw 'Early shutdown'}
    $report=Get-ChildItem -LiteralPath $reports -Filter ("BEL-"+$day.ToString("yyyyMMdd")+"-*.json")|Where-Object LastWriteTimeUtc -ge $close|Sort-Object LastWriteTimeUtc -Descending|Select-Object -First 1
    if(!$report){throw 'Missing daily report'}
    $daily=Get-Content -Raw -LiteralPath $report.FullName|ConvertFrom-Json
    if(!$daily.SqlComplete -or !$daily.ManifestsAvailable -or !$daily.System.Research.Enabled -or
       $daily.System.Research.Drops -or $daily.System.FeatureDrops -or $daily.System.Archive.Dropped -or
       $daily.System.Archive.Pending -or $daily.System.Archive.Failed){throw 'Review daily integrity before evaluation'}
    Push-Location $pythonRoot
    try{
        & .\.venv\Scripts\python.exe -B -m src.bel_v2.prospective --archive $archive --reports $reports --day $RegularSession
        if($LASTEXITCODE){throw 'Review archive before evaluation'}
    }finally{Pop-Location}
    Write-BelCheckpoint 'REVIEW_RECORDED'
}catch{
    Write-BelCheckpoint 'REVIEW_REQUIRED'
    throw
}
