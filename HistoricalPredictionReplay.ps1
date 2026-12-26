[CmdletBinding()]
param(
    [ValidateSet('NIFTY')][string]$Symbol = 'NIFTY',
    [Parameter(Mandatory)][string]$TradingDate,
    [Parameter(Mandatory)][string]$PredictionTime,
    [ValidateSet('PreviousSession','CurrentSession')][string]$WarmupMode = 'PreviousSession',
    [int]$PreviousCandles,
    [string]$PythonRoot = 'D:\Personal\Project_tut\NiftyLightGBM_App'
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'nifty\NseMcpApi.csproj'
$entry = dotnet user-secrets list --project $project | Where-Object { $_ -match '^ConnectionStrings:MarketData\s*=' }
if (!$entry) { throw 'MarketData User Secret missing.' }
try {
    $sql = [System.Data.SqlClient.SqlConnectionStringBuilder]::new(($entry -replace '^ConnectionStrings:MarketData\s*=\s*',''))
} catch { throw 'Invalid MarketData configuration.' }
if (!$sql.IntegratedSecurity -or $sql.InitialCatalog -ne 'NiftyMarketData') {
    throw 'Expected Windows authentication to NiftyMarketData.'
}
$odbc = [System.Data.Odbc.OdbcConnectionStringBuilder]::new()
$odbc.Driver = 'ODBC Driver 17 for SQL Server'
$odbc['Server'] = $sql.DataSource
$odbc['Database'] = $sql.InitialCatalog
$odbc['Trusted_Connection'] = 'Yes'
$odbc['TrustServerCertificate'] = if ($sql.TrustServerCertificate) { 'Yes' } else { 'No' }
$odbc['Encrypt'] = if ($sql.Encrypt) { 'Yes' } else { 'No' }
$options = @('--symbol',$Symbol.ToUpperInvariant(),'--trading-date',$TradingDate,
    '--prediction-time',($PredictionTime -replace '\s+IST$',''),'--warmup-mode',$WarmupMode)
if ($PSBoundParameters.ContainsKey('PreviousCandles')) { $options += @('--previous-candles',"$PreviousCandles") }
$previousConnection = $env:SQL_CONNECTION_STRING
Push-Location -LiteralPath $PythonRoot
try {
    $env:SQL_CONNECTION_STRING = $odbc.ConnectionString
    & '.\.venv\Scripts\python.exe' -B -m src.historical_prediction_replay @options
    if ($LASTEXITCODE -ne 0) { throw 'Historical replay failed.' }
} finally {
    $env:SQL_CONNECTION_STRING = $previousConnection
    Pop-Location
}
