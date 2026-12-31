import os,json,xml.etree.ElementTree as ET,hashlib
from pathlib import Path
from datetime import datetime,timedelta,timezone
from decimal import Decimal
from collections import Counter
import pyodbc,requests
r=Path(r'D:\Project\nifty\nifty');out=r/'output/MarketDataSync/RegisteredIpRecovery';before=json.loads((out/'before.json').read_text())
u=ET.parse(r/'nifty/NseMcpApi.csproj').findtext('.//UserSecretsId');s=json.loads((Path(os.environ['APPDATA'])/'Microsoft/UserSecrets'/u/'secrets.json').read_text(encoding='utf-8-sig'));cs=s.get('ConnectionStrings:MarketData') or s['ConnectionStrings']['MarketData'];parts=dict(x.split('=',1) for x in cs.split(';') if '=' in x)
db=pyodbc.connect('DRIVER={ODBC Driver 17 for SQL Server};SERVER='+parts['Server']+';DATABASE='+parts['Database']+';Trusted_Connection=yes;TrustServerCertificate=yes;',readonly=True,autocommit=True,timeout=15)
c=db.cursor();c.execute("SELECT DB_NAME(),CAST(SERVERPROPERTY('ServerName') AS nvarchar(128))");target=c.fetchone();assert target[0]=='NiftyMarketData' and target[1].lower()==r'DESKTOP-8IQS2SO\SQLEXPRESS123'.lower()
c.execute('SELECT COUNT(*) FROM MarketCandles');total=c.fetchone()[0]
c.execute("SELECT Id,Symbol,Interval,CONVERT(varchar(40),StartUtc,127),[Open],High,Low,[Close],Volume,IsFinal,DataQuality,DATEPART(TZOFFSET,StartUtc) FROM MarketCandles WHERE StartUtc>='2026-12-31T03:45:00+00:00' AND StartUtc<'2026-12-31T10:00:00+00:00' ORDER BY Symbol,Interval,StartUtc")
rows=[dict(zip(['id','symbol','interval','time','open','high','low','close','volume','final','quality','offset'],row)) for row in c.fetchall()]
for row in rows:row['time']=datetime.fromisoformat(row['time'].replace('Z','+00:00'))
coverage=[];groups={};start=datetime(2026,12,31,3,45,tzinfo=timezone.utc)
for symbol,interval in [('BEL',1),('BEL',5),('NIFTY',5),('BANKNIFTY',5),('PSE',5)]:
 a=[x for x in rows if x['symbol']==symbol and x['interval']==interval];groups[(symbol,interval)]={x['time']:x for x in a};expected={start+timedelta(minutes=i*interval) for i in range(375//interval)}
 valid=[x for x in a if x['final'] and x['offset']==0 and (x['quality'] in [3,4] or interval==1 and x['quality']==2) and x['low']>0 and x['low']<=x['open']<=x['high'] and x['low']<=x['close']<=x['high'] and (symbol!='BEL' or x['volume'] is not None and x['volume']>=0)]
 coverage.append(dict(symbol=symbol,interval=interval,expected=len(expected),stored=len(a),eligible=len(valid),missing=len(expected-{x['time'] for x in a}),invalid=len(a)-len(valid),duplicateGroups=sum(v>1 for v in Counter(x['time'] for x in a).values()),nonUtc=sum(x['offset']!=0 for x in a),first=min((x['time'] for x in a),default=None),last=max((x['time'] for x in a),default=None)))
matches=0;differences=[]
for t,five in groups[('BEL',5)].items():
 one=[groups[('BEL',1)].get(t+timedelta(minutes=i)) for i in range(5)]
 if any(x is None or x['volume'] is None for x in one):continue
 aggregate=(one[0]['open'],max(x['high'] for x in one),min(x['low'] for x in one),one[-1]['close'],sum(x['volume'] for x in one))
 expected=tuple(five[k] for k in ['open','high','low','close','volume'])
 if aggregate==expected:matches+=1
 else:differences.append(dict(timestamp=t,aggregate=aggregate,provider=expected,
   minuteInputs=[dict(id=x['id'],time=x['time'],quality=x['quality'],existingBeforeRecovery=x['id']<=before['beforeMaxId']) for x in one],
   fiveMinute=dict(id=five['id'],quality=five['quality'],existingBeforeRecovery=five['id']<=before['beforeMaxId'])))
db.add_output_converter(-155,lambda b:b.hex());c.execute('SELECT * FROM MarketCandles WHERE Id<=? AND Id<>? ORDER BY Id',before['beforeMaxId'],before['repairId']);h=hashlib.sha256();n=0
while True:
 batch=c.fetchmany(4096)
 if not batch:break
 for row in batch:h.update((json.dumps(list(row),default=str,separators=(',',':'))+'\n').encode())
 n+=len(batch)
old_rows_unchanged=n==before['protectedOldRowCount'] and h.hexdigest()==before['protectedOldRowsHash']
c.execute("SELECT COUNT(*) FROM __EFMigrationsHistory");migration_count=c.fetchone()[0];db.close()
models=Path(r'D:\Personal\Project_tut\NiftyLightGBM_App');baseline=json.loads((r/'output/MarketDataSync/integrity-before.json').read_text())['protectedHashes']
for name,expected in baseline.items():
 with (models/name).open('rb') as f:assert hashlib.file_digest(f,'sha256').hexdigest()==expected,name
jobs=requests.get('http://127.0.0.1:5193/api/market/sync/jobs',timeout=15).json();job=next(j for j in jobs if j['id']==before['jobId'])
other=[dict(id=j['id'],state=j['state'],fromDate=j['preview']['fromDate'],toDate=j['preview']['toDate'],actionable=j['preview']['actionable']) for j in jobs if j['id']!=job['id'] and j['createdUtc']>job['updatedUtc']]
if not old_rows_unchanged:assert other,'Unexplained historical-row change; stop and investigate'
folder=Path(os.environ['LOCALAPPDATA'])/'NiftyPrediction/market-sync'/job['id'];scored=Counter();unavailable=Counter();frames=0
for file in folder.glob('retrospective-predictions-*.jsonl'):
 for line in file.read_text().splitlines():
  try:frame=json.loads(line)
  except json.JSONDecodeError:
   if job['active']:continue
   raise
  frames+=1
  for p in frame.get('five',[]):
   if p['status']=='RESEARCH_ONLY':scored[p['target']]+=1
   else:unavailable[p['abstentionReason']]+=1
  for p in frame.get('minute',{}).get('predictions',[]):
   if p['status']=='RESEARCH_ONLY':scored[p['target']]+=1
   else:unavailable[p.get('reason','UNAVAILABLE')]+=1
  if frame.get('Status')=='UNAVAILABLE':unavailable[frame.get('Reason','UNAVAILABLE')]+=15
report=dict(beforeCount=before['beforeCount'],currentGlobalCount=total,requestedJobInserted=sum(x['inserted'] for x in job['results']),requestedJobRepaired=sum(x['repaired'] for x in job['results']),oldRowsStillUnchanged=old_rows_unchanged,additionalLaterJobs=other,firstPostCollectionPreservationSnapshot='verified-postcollection-before-other-sync.json',protectedFilesUnchanged=len(baseline),migrations=migration_count,coverage=coverage,belOhlcvMatches=matches,belOhlcvMismatches=differences,repair=next(x for x in rows if x['id']==before['repairId']),jobState=job['state'],researchStillRunning=job['active'],results=job['results'],research=job.get('research'),retrospectiveFrames=frames,scoredByTarget=dict(scored),unavailabilityReasons=dict(unavailable),researchOnly=True,decision='NO_TRADE')
(out/'verification.json').write_text(json.dumps(report,default=str,indent=2));print(json.dumps(report,default=str,indent=2))
