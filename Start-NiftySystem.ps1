[CmdletBinding()]
param(
    [ValidateSet('Historical','Replay','LiveObservation')][string]$Mode='Historical',
    [string]$PythonRoot='D:\Personal\Project_tut\NiftyLightGBM_App',
    [string]$Reports=(Join-Path $env:LOCALAPPDATA 'NiftySystem\reports'),
    [string]$ArchiveRoot='D:\MarketDataArchive',
    [string]$RegularSession,[switch]$PersistenceApproved,[switch]$Depth,[switch]$Futures,
    [switch]$Options,[switch]$ArchiveApproved,[switch]$PreflightOnly,[switch]$OpenDashboard,
    [switch]$StopAllAtClose,[switch]$VerifyBindingOnly,[switch]$Prospective,[switch]$V3Prospective
)
. "$PSScriptRoot\NiftySystem.Common.ps1"
$live=$Mode -eq 'LiveObservation'
$Mode=(@('Historical','Replay','LiveObservation')|Where-Object {$_ -eq $Mode})
$front=Join-Path $PythonRoot 'app\frontend'
$python=Join-Path $PythonRoot '.venv\Scripts\python.exe'
$cli=Join-Path $front 'node_modules\@angular\cli\bin\ng.js'
$node=(Get-Command node.exe).Source
$dotnet=(Get-Command dotnet.exe).Source
$api=Join-Path $PSScriptRoot 'nifty'
$null=New-Item -ItemType Directory -Force -Path $runtime
$lock=[Threading.Mutex]::new($false,'Local\NiftySystemOwnership')
if(!$lock.WaitOne(1000)){throw 'Launcher already active'}
$envBefore=@{}
function Set-NiftyProcessSetting($Key,$Value){
    if(!$envBefore.ContainsKey($Key)){$envBefore[$Key]=[Environment]::GetEnvironmentVariable($Key)}
    [Environment]::SetEnvironmentVariable($Key,[string]$Value,'Process')
}
function Start-NiftyService([int]$Port,$Exe,$Arguments,$Folder){
    $tracked=$state.Processes|Where-Object Port -eq $Port
    if(Test-NiftyService $Port $Mode){
        if($Port -eq 5193 -and $live -and (!$tracked -or $state.Profile -ne $selection)){throw 'Incompatible live profile'}
        Write-Host "Reused healthy service $Port"
        return
    }
    if($tracked -or [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains $Port){
        throw "Port $Port has an incompatible or unhealthy service. No process replaced."
    }
    $proc=Start-Process -FilePath $Exe -ArgumentList $Arguments -WorkingDirectory $Folder -WindowStyle Hidden -PassThru
    $identity=Get-NiftyIdentity $proc.Id
    if(!$identity){if(!$proc.HasExited){Stop-Process -InputObject $proc};throw "Could not verify process $Port"}
    $item=[pscustomobject]@{Port=$Port;Number=$proc.Id;Identity=$identity}
    $state.Processes=@($state.Processes)+$item
    $added.Add($item)
    Save-NiftyState
    $end=[datetime]::UtcNow.AddMinutes(4)
    do{
        if($proc.HasExited){throw "Service $Port exited during startup"}
        if(Test-NiftyService $Port $Mode){
            if($Port -in 8000,8188,8190,8193){
                $child=Get-CimInstance Win32_Process -Filter "ParentProcessId=$($proc.Id) AND Name LIKE 'python%.exe'"|Where-Object {$_.CommandLine -like '*uvicorn*'}|Select-Object -First 1
                if($child){
                    $item|Add-Member NoteProperty Child $child.ProcessId
                    $item|Add-Member NoteProperty ChildIdentity (Get-NiftyIdentity $child.ProcessId)
                    Save-NiftyState
                }
            }
            Write-Host "Started healthy service $Port";return
        }
        Start-Sleep -Milliseconds 750
    }while([datetime]::UtcNow -lt $end)
    throw "Health timeout on $Port"
}
$added=[Collections.Generic.List[object]]::new()
try{
    if($Prospective -and (!$live -or !$ArchiveApproved -or !$Depth)){
        throw 'Prospective observation requires LiveObservation, depth and explicit archive approval'
    }
    if($V3Prospective -and !$Prospective){throw 'V3 requires approved prospective capture'}
    if(!$live -and ($Depth -or $Futures -or $Options -or $ArchiveApproved -or $PersistenceApproved -or $StopAllAtClose)){
        throw 'Live switches require LiveObservation'
    }
    if($VerifyBindingOnly -and !$live){throw 'Binding verification requires LiveObservation'}
    if(!(Test-Path $python) -or !(Test-Path $cli) -or $hashes.Count -ne 5){throw 'Missing virtual environment, Angular CLI or five baselines'}
    foreach($name in $hashes.Keys){
        if((Get-FileHash (Join-Path "$PythonRoot\models" $name)).Hash -ne $hashes[$name]){throw "Model mismatch $name"}
    }
    Push-Location $PythonRoot
    try {
        & $python -B -m src.bel_v2.prospective --verify
        if($LASTEXITCODE){throw 'V2 research verification failed'}
        if($V3Prospective){& $python -B -m src.bel_v2.calibration.prospective_api}
    } finally { Pop-Location }
    if($LASTEXITCODE){throw 'Python dependency check failed'}
    $today=[TimeZoneInfo]::ConvertTimeBySystemTimeZoneId([datetime]::UtcNow,'India Standard Time').ToString('yyyy-MM-dd')
    if($live -and !$VerifyBindingOnly){
        if(!$PersistenceApproved -or $RegularSession -ne $today){throw 'Explicit SQL/report retention authorization and a confirmed regular session date are required'}
        $sync=& w32tm.exe /query /status 2>&1
        if($LASTEXITCODE -or ($sync -join ' ') -notmatch 'Leap Indicator:\s*0' -or
            ($sync -join ' ') -match 'Local CMOS|Free-running' -or ($sync -join ' ') -notmatch 'Last Successful Sync Time:\s*([^\r\n]+?)\s+Source:'){
            throw 'Recent clock synchronization cannot be verified'
        }
        $age=[datetime]::Now-[datetime]::Parse($Matches[1])
        if($age.TotalHours -lt 0 -or $age.TotalHours -gt 24){throw 'Clock sync older than one day'}
    }
    $selection="$Mode|$RegularSession|$Depth|$Futures|$Options|$ArchiveApproved|$ArchiveRoot|$Reports|$Prospective"
    if($V3Prospective){$selection+='|V3'}
    $state=Read-NiftyState
    if($state){
        $state.Processes=@($state.Processes|Where-Object {$_.Identity -and (Get-NiftyIdentity $_.Number) -eq $_.Identity})
        if(!$state.Processes.Count){$state=$null}
    }
    if($state -and $state.Profile -ne $selection -and !$PreflightOnly -and !$VerifyBindingOnly){throw 'Stop the current launcher profile before changing mode'}
    if(!$state){$state=[pscustomobject]@{Run=[guid]::NewGuid().ToString();Mode=$Mode;Profile=$selection;Processes=@()}}
    $build=Join-Path $runtime 'api'
    $dll=Join-Path $build 'NseMcpApi.dll'
    if(!($state.Processes|Where-Object Port -eq 5193)){
        & $dotnet build "$api\NseMcpApi.csproj" -c Release -o $build *> "$runtime\build.log"
        if($LASTEXITCODE){throw "API build failed. See $runtime\build.log"}
    }
    Set-NiftyProcessSetting 'DOTNET_ENVIRONMENT' 'Development'
    Set-NiftyProcessSetting 'ASPNETCORE_ENVIRONMENT' 'Development'
    Set-NiftyProcessSetting 'NG_CLI_ANALYTICS' 'false'
    Set-NiftyProcessSetting 'BelV2__Archive__RootPath' $ArchiveRoot
    $settings=@{Mode=$Mode;PersistenceApproved=$PersistenceApproved.IsPresent;RegularSession=$RegularSession;
        Depth=$Depth.IsPresent;Futures=$Futures.IsPresent;Options=$Options.IsPresent;Archive=$ArchiveApproved.IsPresent;
        Reports=$Reports;StopFile=(Join-Path $runtime ($state.Run+'.stop'));PreflightPassed=$live;
        CheckOnly=$false;BindingOnly=$false;Prospective=$Prospective.IsPresent;V3Prospective=$V3Prospective.IsPresent}
    foreach($key in $settings.Keys){Set-NiftyProcessSetting "Observation__$key" $settings[$key]}
    Push-Location $api
    try{
        if($VerifyBindingOnly){
            & $dotnet $dll --Observation:BindingOnly=true --Observation:PersistenceApproved=true --Observation:RegularSession=$today
        }else{
            & $dotnet $dll --Observation:CheckOnly=true
        }
        if($LASTEXITCODE){throw 'Offline API preflight failed'}
    }finally{Pop-Location}
    if($PreflightOnly -or $VerifyBindingOnly){return}
    Start-NiftyService 8000 $python '-B -m uvicorn src.inference_api:app --host 127.0.0.1 --port 8000 --no-access-log' $PythonRoot
    Start-NiftyService 8188 $python '-B -m uvicorn src.bel_api:app --host 127.0.0.1 --port 8188 --no-access-log' $PythonRoot
    Start-NiftyService 8190 $python '-B -m uvicorn src.bel_early_api:app --host 127.0.0.1 --port 8190 --no-access-log' $PythonRoot
    Start-NiftyService 8193 $python '-B -m uvicorn src.bel_v2.calibration.api:app --host 127.0.0.1 --port 8193 --no-access-log' $PythonRoot
    Start-NiftyService 5193 $dotnet ('"'+$dll+'" --urls http://127.0.0.1:5193') $api
    Start-NiftyService 4200 $node ('"'+$cli+'" serve --proxy-config proxy.conf.json --host 127.0.0.1 --port 4200') $front
    if($StopAllAtClose -and ($added|Where-Object Port -eq 5193)){
        Start-Process powershell.exe -WindowStyle Hidden -ArgumentList ('-NoProfile -File "'+"$PSScriptRoot\Stop-NiftySystem.ps1"+'" -AfterApiRun '+$state.Run)
    }
    if($OpenDashboard){Start-Process $uiUrl}
    Write-Host "$Mode ready $uiUrl"
}catch{
    if($added.Count){
        $prior=@($state.Processes|Where-Object {$added.Number -notcontains $_.Number})
        Stop-NiftyOwned ([pscustomobject]@{Run=$state.Run;Processes=$added})
        if($prior.Count){$state.Processes=$prior;Save-NiftyState}
    }
    throw
}finally{
    foreach($key in $envBefore.Keys){[Environment]::SetEnvironmentVariable($key,$envBefore[$key],'Process')}
    $lock.ReleaseMutex()
    $lock.Dispose()
}
