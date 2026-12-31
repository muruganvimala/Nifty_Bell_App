import os,json,hashlib,sys,xml.etree.ElementTree as ET
from pathlib import Path
import pyodbc
root=Path(r'D:\Project\nifty\nifty'); project=Path(r'D:\Personal\Project_tut\NiftyLightGBM_App')
out=root/'output/MarketDataSync';out.mkdir(parents=True,exist_ok=True)
uid=ET.parse(root/'nifty/NseMcpApi.csproj').findtext('.//UserSecretsId')
secrets=json.loads((Path(os.environ['APPDATA'])/'Microsoft/UserSecrets'/uid/'secrets.json').read_text(encoding='utf-8-sig'))
cs=secrets.get('ConnectionStrings:MarketData') or secrets['ConnectionStrings']['MarketData'];parts=dict(p.split('=',1) for p in cs.split(';') if '=' in p)
db=pyodbc.connect('DRIVER={ODBC Driver 17 for SQL Server};SERVER='+parts['Server']+';DATABASE='+parts['Database']+';Trusted_Connection=yes;TrustServerCertificate=yes;',readonly=True,autocommit=True,timeout=15)
db.add_output_converter(-155,lambda value:value.hex())
c=db.cursor();c.execute('SELECT DB_NAME()');assert c.fetchone()[0]=='NiftyMarketData'
counts={};digests={}
for table in ['MarketCandles','MarketCollectionStatuses','MarketLiveCollectorStatuses','PredictionHistory','BelPaperSignals','__EFMigrationsHistory']:
    c.execute('SELECT OBJECT_ID(?,?)',table,'U')
    if not c.fetchone()[0]:counts[table]='MISSING';continue
    c.execute('SELECT * FROM ['+table+'] ORDER BY 1');h=hashlib.sha256();n=0
    while True:
        rows=c.fetchmany(4096)
        if not rows:break
        for row in rows:h.update((json.dumps(list(row),default=str,separators=(',',':'))+'\n').encode())
        n+=len(rows)
    counts[table]=n;digests[table]=h.hexdigest()
db.close()
files=set((project/'models').glob('*.joblib'))
for p in ['models/bel','models/bel_early_1m_v1','models/bel_v3_experiments/SEL-R02-01','models/bel_v3_experiments/MINUTE-R02-01']:
    files.update(f for f in (project/p).rglob('*') if f.is_file())
for p in ['R01','R02']:
    files.update(f for f in (project/'data/bel_v2'/p).glob('*') if f.is_file())
models=project/'models/bel_v3_experiments'
plans=json.loads((models/'SEL-R02-01/plans.json').read_text())
files.update(models/'OPT-R02-01'/p['model']['frozenFile'] for p in plans.values())
for p in ['models/bel_v2_experiments/WF01R','models/bel_v2_experiments/CAL01']:
    files.update(f for f in (project/p).glob('*manifest*') if f.is_file())
hashes={str(f.relative_to(project)):hashlib.file_digest(f.open('rb'),'sha256').hexdigest() for f in sorted(files)}
report=dict(counts=counts,sqlHashes=digests,protectedHashes=hashes)
tag=sys.argv[1];(out/('integrity-'+tag+'.json')).write_text(json.dumps(report,indent=2))
if tag=='after':assert report==json.loads((out/'integrity-before.json').read_text()),'Integrity changed'
print(json.dumps(dict(counts=counts,protectedFiles=len(files),unchanged=tag=='after')))
