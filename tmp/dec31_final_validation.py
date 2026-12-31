"""Read-only SQL/release verification for the active research capture."""
import os,json,hashlib,xml.etree.ElementTree as ET
from pathlib import Path
from decimal import Decimal
from datetime import datetime,timezone,timedelta
import pyodbc,requests
root=Path(r'D:\Project\nifty\nifty');pyroot=Path(r'D:\Personal\Project_tut\NiftyLightGBM_App');out=root/'output/Dec31_Urgent_Recovery'
report={'capturedUtc':datetime.now(timezone.utc).isoformat()}
secret_id=ET.parse(root/'nifty/NseMcpApi.csproj').findtext('.//UserSecretsId')
secret=json.loads((Path(os.environ['APPDATA'])/'Microsoft/UserSecrets'/secret_id/'secrets.json').read_text(encoding='utf-8-sig'))
conn=secret.get('ConnectionStrings:MarketData') or secret['ConnectionStrings']['MarketData'];parts=dict(p.split('=',1) for p in conn.split(';') if '=' in p)
db=pyodbc.connect('DRIVER={ODBC Driver 17 for SQL Server};SERVER='+parts['Server']+';DATABASE='+parts['Database']+';Trusted_Connection=yes;TrustServerCertificate=yes;',readonly=True,autocommit=True,timeout=15)
c=db.cursor();c.execute('SELECT DB_NAME()');assert c.fetchone()[0]=='NiftyMarketData'
c.execute("SELECT Id,Symbol,Interval,CONVERT(varchar(40),StartUtc,127),[Open],High,Low,[Close],Volume,IsFinal,DataQuality,DATEPART(TZOFFSET,StartUtc) FROM MarketCandles WHERE StartUtc>='2026-12-31T03:45:00+00:00' ORDER BY Symbol,Interval,StartUtc")
rows=[dict(zip(['id','symbol','interval','start','open','high','low','close','volume','final','quality','offset'],row)) for row in c.fetchall()];db.close()
for row in rows:row['time']=datetime.fromisoformat(row['start'].replace('Z','+00:00'))
report['sql']={'rowsToday':len(rows),'invalidOhlc':sum(not(r['low']>0 and r['low']<=r['open']<=r['high'] and r['low']<=r['close']<=r['high']) for r in rows),
    'incomplete':sum(not r['final'] for r in rows),'nonUtc':sum(r['offset']!=0 for r in rows),'duplicates':len(rows)-len({(r['symbol'],r['interval'],r['start']) for r in rows}),
    'outOfSession':sum(not(datetime(2026,12,31,3,45,tzinfo=timezone.utc)<=r['time']<datetime(2026,12,31,10,0,tzinfo=timezone.utc)) for r in rows)}
groups={}
for row in rows:groups.setdefault((row['symbol'],row['interval']),[]).append(row)
report['coverage']=[]
for (symbol,interval),values in groups.items():
    actual={r['time'] for r in values};start=datetime(2026,12,31,3,45,tzinfo=timezone.utc);last=max(actual)
    expected={start+timedelta(minutes=i*interval) for i in range(int((last-start).total_seconds()/(60*interval))+1)}
    report['coverage'].append(dict(symbol=symbol,interval=interval,rows=len(values),first=min(actual),last=last,missingStarts=sorted(expected-actual),
        invalidBelVolume=sum(r['volume'] is None or r['volume']<0 for r in values) if symbol=='BEL' else None))
minute={r['time']:r for r in groups[('BEL',1)]};exact=missing=mismatch=0
for r in groups[('BEL',5)]:
    bars=[minute.get(r['time']+timedelta(minutes=i)) for i in range(5)]
    if any(b is None or b['volume'] is None for b in bars):missing+=1;continue
    actual=(r['open'],r['high'],r['low'],r['close'],r['volume'])
    aggregate=(bars[0]['open'],max(b['high'] for b in bars),min(b['low'] for b in bars),bars[-1]['close'],sum(b['volume'] for b in bars))
    if actual==aggregate:exact+=1
    else:mismatch+=1
report['crossInterval']={'exactOhlcv':exact,'missingMinuteInputs':missing,'mismatches':mismatch}
original=json.loads((Path(os.environ['LOCALAPPDATA'])/'NiftyPrediction/historical-raw/dec31-opening-recovery/original-projections.json').read_text())
report['originalOpeningRowsUnchanged']=all(any(r['id']==o['Id'] and r['symbol']==o['Symbol'] and r['quality']==o['DataQuality'] and r['volume']==(None if o['Volume'] is None else Decimal(str(o['Volume']))) and all(r[k]==Decimal(str(o[k.title()])) for k in ['open','high','low','close']) for r in rows) for o in original['Rows'])
models=pyroot/'models/bel_v3_experiments';report['models']=[]
for release in ['SEL-R02-01','MINUTE-R02-01']:
    plans=json.loads((models/release/'plans.json').read_text())
    for key,p in plans.items():
        file=models/'OPT-R02-01'/p['model']['frozenFile'] if release=='SEL-R02-01' else models/release/key/'model.joblib'
        expected=p['model']['sha256'] if release=='SEL-R02-01' else p['modelHash'];actual=hashlib.sha256(file.read_bytes()).hexdigest();assert actual==expected
        report['models'].append(dict(target=key,release=release,hash=actual,hashVerified=True,horizon=p.get('horizon',p.get('horizonMinutes'))))
live=requests.get('http://127.0.0.1:5193/api/bel/v3/observation/latest',timeout=15).json()
minute_status=requests.get('http://127.0.0.1:5193/api/bel/v3/minute-research/observation/status',timeout=10)
report['liveMinuteObserverHttpStatus']=minute_status.status_code
for model in report['models']:
    found=next((r for r in live if r['score']['target']==model['target']),None)
    model['liveStatus']=found['score']['status'] if found else 'OBSERVER_NOT_LOADED'
    model['liveReason']=found['score']['abstentionReason'] if found else 'NO_LOADED_LIVE_MINUTE_WORKER'
report['system']=requests.get('http://127.0.0.1:5193/api/bel/v2/system/status',timeout=15).json()
(out/'final-validation-1305.json').write_text(json.dumps(report,default=str,indent=2))
print(json.dumps({k:report[k] for k in ['capturedUtc','sql','crossInterval','originalOpeningRowsUnchanged','liveMinuteObserverHttpStatus']}));print('Verified model hashes',len(report['models']))
