$ErrorActionPreference='Stop'
. "$PSScriptRoot\..\NiftySystem.Common.ps1"
$lock=[Threading.Mutex]::new($false,'Local\NiftySystemOwnership')
if(!$lock.WaitOne(1000)){throw 'Launcher ownership busy'}
try{
    $state=Read-NiftyState
    if(!$state -or $state.Mode -ne 'LiveObservation'){throw 'Expected current live owner'}
    $api=$state.Processes|Where-Object Port -eq 5193
    $front=$state.Processes|Where-Object Port -eq 4200
    if(!$api -or !$front -or (Get-NiftyIdentity $api.Number) -ne $api.Identity -or (Get-NiftyIdentity $front.Number) -ne $front.Identity){throw 'Ownership mismatch'}
    $before=Invoke-RestMethod $apiUrl -TimeoutSec 10
    $old=Get-Process -Id $front.Number
    if($old.ProcessName -ne 'node'){throw 'Unexpected dashboard process'}
    Stop-Process -Id $front.Number
    $null=$old.WaitForExit(10000)
    if([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains 4200){throw 'Dashboard port still held; no additional process stopped'}
    $frontRoot='D:\Personal\Project_tut\NiftyLightGBM_App\app\frontend'
    $node=(Get-Command node.exe).Source
    $ng=Join-Path $frontRoot 'node_modules\@angular\cli\bin\ng.js'
    $env:NG_CLI_ANALYTICS='false'
    $proc=Start-Process -FilePath $node -ArgumentList ('"'+$ng+'" serve --proxy-config proxy.conf.json --host 127.0.0.1 --port 4200') -WorkingDirectory $frontRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput "$PSScriptRoot\dashboard-reload.out.log" -RedirectStandardError "$PSScriptRoot\dashboard-reload.err.log"
    $identity=Get-NiftyIdentity $proc.Id
    if(!$identity){throw 'New dashboard identity unavailable'}
    $state.Processes=@($state.Processes|Where-Object Port -ne 4200)+[pscustomobject]@{Port=4200;Number=$proc.Id;Identity=$identity}
    Save-NiftyState
    $after=Invoke-RestMethod $apiUrl -TimeoutSec 10
    if($before.startedUtc -ne $after.startedUtc -or (Get-NiftyIdentity $api.Number) -ne $api.Identity){throw 'API identity changed unexpectedly'}
    [ordered]@{Utc=[datetime]::UtcNow.ToString('o');FrontendReloaded=$true;PreviousPid=$front.Number;NewPid=$proc.Id;ApiStartedUtc=$after.startedUtc;ApiRestarted=$false;CollectorsRestarted=$false}|ConvertTo-Json|Set-Content -Encoding UTF8 "$PSScriptRoot\..\output\Dec31_Urgent_Recovery\dashboard-reload.json"
    'Angular-only reload started; API and collectors preserved'
}finally{$lock.ReleaseMutex();$lock.Dispose()}
