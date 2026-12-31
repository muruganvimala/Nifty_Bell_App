# One operator-approved date per invocation. Never infers permission from credentials.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d{4}-\d{2}-\d{2}$')][string]$RegularSession,
    [switch]$EntitlementsConfirmed,[switch]$ArchiveApproved,[switch]$PersistenceApproved,
    [switch]$Futures,[switch]$Options,[switch]$Schedule,[switch]$PlanOnly,[switch]$V3Prospective,[switch]$Phase6BReport
)
. "$PSScriptRoot\NiftySystem.Common.ps1"
# Persist pre-launch failures too. Previously these checks threw before a log existed.
$reports=Join-Path $runtime 'reports'
$name="BEL-Research-$RegularSession"
if(!$PlanOnly -and !$Schedule){
    $null=New-Item -ItemType Directory -Force -Path $reports
    [ordered]@{utc=[datetime]::UtcNow.ToString('o');stage='PRECHECK_ENTERED'}|ConvertTo-Json -Compress|
        Add-Content -LiteralPath (Join-Path $reports ($name+'.jsonl')) -Encoding UTF8
}
function Stop-BelPrecheck([string]$Code){
    [ordered]@{utc=[datetime]::UtcNow.ToString('o');stage='PRECHECK_FAILED';code=$Code}|ConvertTo-Json -Compress|
        Add-Content -LiteralPath (Join-Path $reports ($name+'.jsonl')) -Encoding UTF8
    throw $Code
}
$day=[datetime]::ParseExact($RegularSession,'yyyy-MM-dd',[cultureinfo]::InvariantCulture)
$zone=[TimeZoneInfo]::FindSystemTimeZoneById('India Standard Time')
$start=[TimeZoneInfo]::ConvertTimeToUtc($day.AddHours(8).AddMinutes(55),$zone)
$calendar=Get-Content -Raw -LiteralPath "$PSScriptRoot\backend\NiftyPrediction.Application\nse-sessions.json" | ConvertFrom-Json
$kind=$calendar.days.$RegularSession
if($kind -notin @('regular','cas1','cas2')){throw 'Unverified, closed or special date. Regular sessions only.'}
if($V3Prospective -and $RegularSession -le '2026-12-29'){throw 'V3 requires a post-freeze session'}
if($Phase6BReport -and (!$V3Prospective -or $RegularSession -ne '2026-12-30')){throw 'Phase 6B report is restricted to the approved one-day V3 session'}
$hours=$calendar.hours.$kind
$end=if($Futures -or $Options){$hours.derivatives}else{$hours.index}
$close=$start.AddMinutes($end-535+2)
$pythonRoot='D:\Personal\Project_tut\NiftyLightGBM_App'
$archive='D:\MarketDataArchive'
$reports=Join-Path $runtime 'reports'
$name="BEL-Research-$RegularSession"
if($PlanOnly){
    [pscustomobject]@{Task=$name;ScheduledUtc=$start;ShutdownUtc=$close;ArchiveExists=(Test-Path -LiteralPath $archive -PathType Container);Mode='PLAN_ONLY';V3=$V3Prospective.IsPresent}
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
    if($V3Prospective){$argsText+=' -V3Prospective'}
    if($Phase6BReport){$argsText+=' -Phase6BReport'}
    $action=New-ScheduledTaskAction -Execute "$PSHOME\powershell.exe" -Argument $argsText -WorkingDirectory $PSScriptRoot
    $trigger=New-ScheduledTaskTrigger -Once -At $start.ToLocalTime()
    $settings=New-ScheduledTaskSettingsSet -ExecutionTimeLimit (New-TimeSpan -Hours 8) -MultipleInstances IgnoreNew
    Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name) -RunLevel Limited
    return
}
if([datetime]::UtcNow -lt $start -or [datetime]::UtcNow -ge $start.AddMinutes(20)){Stop-BelPrecheck 'OUTSIDE_APPROVED_0855_0915_START_WINDOW'}
if(Read-NiftyState){Stop-BelPrecheck 'EXISTING_LAUNCHER_OWNERSHIP_REQUIRES_REVIEW'}
$null=New-Item -ItemType Directory -Force -Path $reports
$log=Join-Path $reports ($name+'.jsonl')
function Write-BelCheckpoint($Stage,$Stats=$null){
    [ordered]@{utc=[datetime]::UtcNow.ToString('o');stage=$Stage;metrics=$Stats} |
        ConvertTo-Json -Depth 8 -Compress |Add-Content -LiteralPath $log -Encoding UTF8
}
Write-BelCheckpoint 'STARTING'
try{
    & "$PSScriptRoot\Start-NiftySystem.ps1" -Mode LiveObservation -RegularSession $RegularSession -PersistenceApproved -Depth -ArchiveApproved -Prospective -V3Prospective:$V3Prospective -Futures:$Futures -Options:$Options -StopAllAtClose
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
            Write-BelCheckpoint 'SAMPLE' ($s|Select-Object state,checkedUtc,cpuPercent,memoryBytes,research,researchV3,featureDrops,archive,sql,python,signalR,predictionFailures,nifty,bel,depth,obiSnapshots,ofi,liquidity,derivatives,coverage)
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
    if($V3Prospective -and (!$daily.System.ResearchV3.Enabled -or $daily.System.ResearchV3.ReviewRequired -or $daily.System.ResearchV3.Drops -or $daily.System.ResearchV3.Pending)){throw 'Review V3 daily integrity before evaluation'}
    Push-Location $pythonRoot
    try{
        & .\.venv\Scripts\python.exe -B -m src.bel_v2.prospective --archive $archive --reports $reports --day $RegularSession
        $v2Exit=$LASTEXITCODE
        $v3Exit=0
        if($V3Prospective){
            & .\.venv\Scripts\python.exe -B -m src.bel_v2.prospective_v3 --archive $archive --reports $reports --day $RegularSession
            $v3Exit=$LASTEXITCODE
        }
        if($v2Exit -or $v3Exit){throw 'Review archive before evaluation'}
        if($V3Prospective){
            $v3Day=Get-Content -Raw -LiteralPath (Join-Path $reports "SEL-R02-01-prospective\$RegularSession.json")|ConvertFrom-Json
            $v3Audit=Get-Content -Raw -LiteralPath (Join-Path $reports "SEL-R02-01-prospective\$RegularSession-inference-audit.json")|ConvertFrom-Json
            $plans=@($v3Audit.plans.PSObject.Properties|ForEach-Object {$_.Value})
            if(!$v3Day.complete -or !$v3Day.eligibleMinutes -or !($plans|Where-Object scored -gt 0) -or
                ($plans|Where-Object {$_.eligibleUnavailable -or $_.scoredOutsideEligible -or $_.lateScores})){
                throw 'Review incomplete or unverified V3 inference before qualification'
            }
            foreach($pair in @('BEL:1','BEL:5','NIFTY:5','BANKNIFTY:5','PSE:5')){
                $slot=@($daily.System.Coverage|Where-Object {"$($_.Symbol):$($_.Minutes)" -eq $pair})
                if($slot.Count -ne 1 -or !$slot[0].Expected -or $slot[0].Valid -ne $slot[0].Expected){
                    throw 'Review incomplete required candle coverage before qualification'
                }
            }
        }
    }finally{Pop-Location}
    Write-BelCheckpoint 'REVIEW_RECORDED'
}catch{
    Write-BelCheckpoint 'REVIEW_REQUIRED'
    throw
}finally{
    Push-Location $pythonRoot
    try{
        & .\.venv\Scripts\python.exe -B -m src.bel_v2.microstructure --inspect-closed --source $archive --day $RegularSession --output $reports *> (Join-Path $reports "BEL-Microstructure-$RegularSession-inspection.log")
    }finally{Pop-Location}
    if($V3Prospective){
        Push-Location $pythonRoot
        try{
            & .\.venv\Scripts\python.exe -B -m src.bel_v2.prospective_v3 --daily-audit --archive $archive --reports $reports --day $RegularSession *> (Join-Path $reports "BEL-V3-$RegularSession-daily-audit.log")
            if($LASTEXITCODE){Write-BelCheckpoint 'V3_DAILY_REPORT_FAILED'}
        }finally{Pop-Location}
    }
    if($Phase6BReport){
        Push-Location $pythonRoot
        try{
            & .\.venv\Scripts\python.exe -B -m src.bel_v2.phase6b_report --day $RegularSession --reports $reports --archive $archive --docs (Join-Path $PSScriptRoot 'docs') *> (Join-Path $reports "BEL-Phase6B-$RegularSession-report.log")
            if($LASTEXITCODE){Write-BelCheckpoint 'PHASE6B_REPORT_FAILED'}
        }finally{Pop-Location}
    }
}
