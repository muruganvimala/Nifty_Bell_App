import json,hashlib,shutil
from pathlib import Path
root=Path(r'D:\MarketDataArchive');target=Path(r'D:\Project\nifty\nifty\output\Dec31_PostClose_Recovery\forensic_source')
assert not target.exists()
reports=[];originals={}
for source in (root/'live/BEL/year=2026/month=12/day=31').glob('*/*/manifest.json'):
    raw=source.read_bytes();originals[source]=raw;m=json.loads(raw);dest=target/source.relative_to(root);dest.parent.mkdir(parents=True)
    listed={p['FileName'] for p in m['Files']}
    for part in m['Files']:
        file=source.parent/part['FileName'];assert hashlib.sha256(file.read_bytes()).hexdigest().upper()==part['SHA256'].upper()
        shutil.copy2(file,dest.parent/file.name)
    reports.append(dict(dataset=m['Dataset'],originalStatus=m['CompletionStatus'],listedRows=sum(p['Rows'] for p in m['Files']),parts=len(m['Files']),unlistedParquet=len(set(p.name for p in source.parent.glob('*.parquet'))-listed),partialFiles=len(list(source.parent.glob('*.partial')))+len(list(source.parent.glob('*.tmp')))))
    # Derived snapshot remains explicitly incomplete. No original manifest is changed.
    m['CompletionStatus']='INCOMPLETE';dest.write_text(json.dumps(m))
assert all(p.read_bytes()==raw for p,raw in originals.items())
(target.parent/'forensic-provenance.json').write_text(json.dumps(dict(classification='RETROSPECTIVE_INCOMPLETE_FORENSIC_SNAPSHOT',originalManifestsUnchanged=True,datasets=reports),indent=2))
print(json.dumps(dict(datasets=len(reports),verifiedCopiedParts=sum(r['parts'] for r in reports),unlistedParquet=sum(r['unlistedParquet'] for r in reports))))
