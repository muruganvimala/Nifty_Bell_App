$ErrorActionPreference='Stop'
$runtime=Join-Path $env:LOCALAPPDATA 'NiftySystem'
$stateFile=Join-Path $runtime 'owned.json'
$apiUrl='http://127.0.0.1:5193/api/bel/v2/system/status'
$uiUrl='http://127.0.0.1:4200'
function Get-NiftyIdentity([int]$Number){
    $item=Get-CimInstance Win32_Process -Filter "ProcessId=$Number"
    if(!$item -or !$item.CommandLine){return ''}
    $sha=[Security.Cryptography.SHA256]::Create()
    try{
        $key=$item.ExecutablePath+'|'+$item.CreationDate.ToUniversalTime().Ticks+'|'+$item.CommandLine
        return [Convert]::ToBase64String($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($key)))
    }finally{$sha.Dispose()}
}
function Read-NiftyState {
    if(Test-Path -LiteralPath $stateFile){Get-Content -Raw -LiteralPath $stateFile|ConvertFrom-Json}
}
function Save-NiftyState {
    $state|ConvertTo-Json -Depth 6|Set-Content -Encoding UTF8 -LiteralPath "$stateFile.new"
    Move-Item -LiteralPath "$stateFile.new" -Destination $stateFile -Force
}
function Test-NiftyService([int]$Port,[string]$Mode){
    try{
        if($Port -eq 4200){
            $page=Invoke-WebRequest "$uiUrl/" -UseBasicParsing -TimeoutSec 5
            return ($page.Content -match 'NIFTY Research Dashboard' -and
                (Invoke-RestMethod "$uiUrl/api/bel/v2/system/status" -TimeoutSec 4).mode -eq $Mode)
        }
        if($Port -eq 5193){
            $health=Invoke-RestMethod $apiUrl -TimeoutSec 4
            return ($health.mode -eq $Mode -and $health.sql -eq 'HEALTHY' -and $health.python.nifty -and $health.python.bel5 -and $health.python.bel1 -and $health.python.cal01 -and (!$V3Prospective -or ($health.python.v3 -and $health.researchV3.enabled -and !$health.researchV3.reviewRequired)))
        }
        if($Port -eq 8193){
            $v=Invoke-RestMethod 'http://127.0.0.1:8193/model-status' -TimeoutSec 5 -MaximumRedirection 0
            if($V3Prospective){
                $v3=Invoke-RestMethod 'http://127.0.0.1:8193/v3/model-status' -TimeoutSec 5 -MaximumRedirection 0
                if($v3.release -ne 'cfb4d4a60e9d4ffb346a3c62f4c1fc906003fc10eff40538b1d367e18b43d59a' -or $v3.decision -ne 'NO_TRADE' -or !$v3.researchOnly -or $v3.activation -or $v3.plans.Count -ne 5){return $false}
            }
            return ($v.release -eq '4abae9b5fb33cbe5de31e5288691bfd9f3c425c522deda11009dc266e192de2e' -and
                $v.researchOnly -eq $true -and $v.activation -eq $false -and $v.decision -eq 'NO_TRADE' -and $v.plans.Count -eq 71)
        }
        $v=Invoke-RestMethod "http://127.0.0.1:$Port/health" -TimeoutSec 5
        if($v.status -ne 'ok'){return $false}
        switch($Port){
            8000 { return $v.modelHash -eq $hashes['nifty_lightgbm.joblib'] }
            8188 { return $v.service -eq 'BEL5' -and $v.hashes.direction -eq $hashes['bel/direction.txt'] -and $v.hashes.risk -eq $hashes['bel/risk.txt'] }
            8190 { return $v.service -eq 'BEL1' -and $v.hashes.A -eq $hashes['bel_early_1m_v1/A.txt'] -and $v.hashes.B -eq $hashes['bel_early_1m_v1/B.txt'] }
        }
    }catch{return $false}
    return $false
}
$hashes=@{}
Get-Content "$PSScriptRoot\docs\BEL_V2_Architecture_Audit.md"|ForEach-Object {
    if($_ -match '^\| (\S+) \| ([\da-f]{64}) \|'){$hashes[$Matches[1]]=$Matches[2]}
}
function Stop-NiftyOwned($Snapshot){
    if(!$Snapshot){return}
    foreach($port in 4200,5193,8193,8190,8188,8000){
        foreach($p in $Snapshot.Processes|Where-Object Port -eq $port){
            if(!$p.Identity -or (Get-NiftyIdentity $p.Number) -ne $p.Identity){continue}
            $proc=Get-Process -Id $p.Number -ErrorAction SilentlyContinue
            if(!$proc){continue}
            if($port -eq 5193){
                $signal=Join-Path $runtime (([guid]$Snapshot.Run).ToString()+'.stop')
                [IO.File]::WriteAllText($signal,'stop')
                if(!$proc.WaitForExit(450000)){throw 'API drain deadline exceeded. Check service before stopping dependencies.'}
            }elseif((Get-NiftyIdentity $p.Number) -eq $p.Identity){
                # The virtual environment redirector can start a versioned python child.
                if(!$p.Child -and $port -in 8000,8188,8190,8193){
                    $leaf=Get-CimInstance Win32_Process -Filter "ParentProcessId=$($p.Number) AND Name LIKE 'python%.exe'" |
                        Where-Object {$_.CommandLine -match "uvicorn .*--port $port( |$)"}|Select-Object -First 1
                    if($leaf -and $leaf.CreationDate -ge $proc.StartTime.AddSeconds(-1)){
                        $p|Add-Member NoteProperty Child $leaf.ProcessId -Force
                        $p|Add-Member NoteProperty ChildIdentity (Get-NiftyIdentity $leaf.ProcessId) -Force
                    }
                }
                if($p.Child -and $p.ChildIdentity -and (Get-NiftyIdentity $p.Child) -eq $p.ChildIdentity){
                    Stop-Process -Id $p.Child -Force
                    $null=$proc.WaitForExit(3000)
                }
                if(!$proc.HasExited){Stop-Process -InputObject $proc -Force}
                $null=$proc.WaitForExit(12000)
            }
            Write-Host "Stopped owned service $port"
        }
    }
    if((Read-NiftyState).Run -eq $Snapshot.Run){Remove-Item -LiteralPath $stateFile}
}
