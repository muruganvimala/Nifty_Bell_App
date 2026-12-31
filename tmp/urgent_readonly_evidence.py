import json,os,xml.etree.ElementTree as ET,hashlib
from pathlib import Path
from datetime import datetime,timezone
import requests,pyodbc
root=Path(r'D:\Project\nifty\nifty');out=root/'output/Dec31_Urgent_Recovery';out.mkdir(parents=True,exist_ok=True)
report={'capturedUtc':datetime.now(timezone.utc).isoformat()}
for name,path in [('system','/api/bel/v2/system/status'),('book','/api/bel/v2/order-book/latest'),('feature','/api/bel/v2/features'),('featureQuality','/api/bel/v2/features/quality'),('v3','/api/bel/v3/observation/latest')]:
    response=requests.get('http://127.0.0.1:5193'+path,timeout=30)
    report[name]=response.json() if response.ok else {'http':response.status_code}
secret_id=ET.parse(root/'nifty/NseMcpApi.csproj').findtext('.//UserSecretsId')
secret=json.loads((Path(os.environ['APPDATA'])/'Microsoft/UserSecrets'/secret_id/'secrets.json').read_text(encoding='utf-8-sig'))
conn=secret.get('ConnectionStrings:MarketData') or secret['ConnectionStrings']['MarketData']
parts=dict(p.split('=',1) for p in conn.split(';') if '=' in p)
connection=pyodbc.connect('DRIVER={ODBC Driver 17 for SQL Server};SERVER='+parts['Server']+';DATABASE='+parts['Database']+';Trusted_Connection=yes;TrustServerCertificate=yes;',readonly=True,autocommit=True,timeout=15)
c=connection.cursor();c.execute('SELECT DB_NAME()');assert c.fetchone()[0]=='NiftyMarketData'
c.execute("SELECT Symbol,Interval,CONVERT(varchar(40),StartUtc,127),[Open],High,Low,[Close],Volume,IsFinal,DataQuality,ObservedTickCount FROM MarketCandles WHERE StartUtc>='2026-12-31T03:45:00+00:00' AND StartUtc<'2026-12-31T04:15:00+00:00' ORDER BY Symbol,Interval,StartUtc")
report['openingRows']=[list(row) for row in c.fetchall()]
c.execute("SELECT Symbol,Interval,COUNT(*),CONVERT(varchar(40),MIN(StartUtc),127),CONVERT(varchar(40),MAX(StartUtc),127),SUM(CASE WHEN Volume IS NULL THEN 1 ELSE 0 END) FROM MarketCandles WHERE StartUtc>='2026-12-31T00:00:00+00:00' GROUP BY Symbol,Interval")
report['todaySql']=[list(row) for row in c.fetchall()];connection.close()
manifests=[]
for path in Path(r'D:\MarketDataArchive').glob('**/year=2026/month=12/day=31/**/manifest.json'):
    m=json.loads(path.read_text());manifests.append({k:m.get(k) for k in ['Dataset','SessionId','CompletionStatus','TotalRows','FirstTimestampUtc','LastTimestampUtc']})
report['archives']=manifests
models=Path(r'D:\Personal\Project_tut\NiftyLightGBM_App/models/bel_v3_experiments')
report['protectedManifests']={str(p.relative_to(models)):hashlib.sha256(p.read_bytes()).hexdigest() for p in models.glob('*/manifest.json')}
stamp=datetime.now(timezone.utc).strftime('%H%M%S')
(out/f'evidence-{stamp}.json').write_text(json.dumps(report,default=str,indent=2))
print(json.dumps({'capturedUtc':report['capturedUtc'],'openingRows':report['openingRows'],'todaySql':report['todaySql'],'archiveSessions':len(set(m['SessionId'] for m in manifests)),'featureReason':report['feature'].get('result',{}).get('reason') if report['feature'].get('result') else None,'out':str(out/f'evidence-{stamp}.json')},default=str))

