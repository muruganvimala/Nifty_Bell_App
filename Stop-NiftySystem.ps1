param([string]$AfterApiRun)
. "$PSScriptRoot\NiftySystem.Common.ps1"
$state=Read-NiftyState
if(!$state){Write-Host STOPPED;return}
if($AfterApiRun){
    if($state.Run -ne $AfterApiRun){return}
    $api=$state.Processes|Where-Object Port -eq 5193
    if(!$api){return}
    if((Get-NiftyIdentity $api.Number) -eq $api.Identity){Wait-Process -Id $api.Number -ErrorAction SilentlyContinue}
}
$lock=[Threading.Mutex]::new($false,'Local\NiftySystemOwnership')
try{
    if(!$lock.WaitOne(30000)){throw 'Launcher busy'}
    try{if((Read-NiftyState).Run -eq $state.Run){Stop-NiftyOwned $state}}finally{$lock.ReleaseMutex()}
}finally{$lock.Dispose()}
