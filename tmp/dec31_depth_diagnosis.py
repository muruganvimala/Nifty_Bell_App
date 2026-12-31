import json,hashlib
from pathlib import Path
from collections import Counter
import numpy as np
import pandas as pd
import pyarrow.parquet as pq
root=Path(r'D:\MarketDataArchive\live\BEL\year=2026\month=12')
out=Path(r'D:\Project\nifty\nifty\output\Dec31_Urgent_Recovery')
report={'capturedUtc':pd.Timestamp.now(tz='UTC').isoformat()}
report['priorIncomplete']=[]
for path in (root/'day=30').glob('*/*/manifest.json'):
    m=json.loads(path.read_text())
    if m['CompletionStatus']!='COMPLETED':report['priorIncomplete'].append({k:m.get(k) for k in ['Dataset','SessionId','CompletionStatus','TotalRows','GapCount','InvalidCount','DroppedCount']})
frames={}
for dataset in ['market_depth','diagnostics']:
    paths=list((root/'day=31'/dataset).glob('*/manifest.json'));assert len(paths)==1
    path=paths[0];m=json.loads(path.read_text());parts=[];verified=0
    for part in m['Files']:
        file=path.parent/part['FileName'];assert hashlib.sha256(file.read_bytes()).hexdigest().upper()==part['SHA256'].upper()
        pf=pq.ParquetFile(file);columns=[k for k in ['ExchangeTimestampUtc','ReceivedTimestampUtc','AvailableAtUtc','SequenceNumber','Reason','Count'] if k in pf.schema.names]
        parts.append(pf.read(columns=columns).to_pandas());verified+=1
    frame=pd.concat(parts,ignore_index=True)
    for key in ['ExchangeTimestampUtc','ReceivedTimestampUtc','AvailableAtUtc']:
        if key in frame:frame[key]=pd.to_datetime(frame[key].astype('int64')*100,unit='ns',utc=True)
    frames[dataset]=frame
    report[dataset]={'rows':len(frame),'verifiedParts':verified,'columns':list(frame)}
b=frames['market_depth'].sort_values('ReceivedTimestampUtc');d=frames['diagnostics']
report['diagnostics']['reasons']=d.groupby('Reason').Count.sum().astype(int).to_dict() if 'Count' in d else d.Reason.value_counts().to_dict()
for name,cut in [('through1239',pd.Timestamp('2026-12-31T07:09:00Z')),('captured',pd.Timestamp.now(tz='UTC'))]:
    x=b[b.ReceivedTimestampUtc<=cut];received=x.ReceivedTimestampUtc.diff().dt.total_seconds();exchange=x.ExchangeTimestampUtc.diff().dt.total_seconds()
    gaps=(received>3)|(exchange>3)
    report[name]={'accepted':len(x),'receiptGapOver3s':int((received>3).sum()),'exchangeGapOver3s':int((exchange>3).sum()),'combinedTimeGaps':int(gaps.sum()),
        'receiptMedianSeconds':float(received.median()),'receiptP95Seconds':float(received.quantile(.95)),'receiptMaximumSeconds':float(received.max()),
        'nonConsecutiveForwardSequencePairs':int((x.SequenceNumber.diff()>1).sum()),'sequenceBackwards':int((x.SequenceNumber.diff()<0).sum()),
        'arrivalDelayMedianMs':float(((x.ReceivedTimestampUtc-x.ExchangeTimestampUtc).dt.total_seconds()*1000).median())}
    clock=d[d.Reason=='INVALID_EXCHANGE_CLOCK'].AvailableAtUtc.sort_values().astype('int64').to_numpy()
    times=x.ReceivedTimestampUtc.astype('int64').to_numpy();n=np.searchsorted(clock,times[1:],side='right')-np.searchsorted(clock,times[:-1],side='right')
    report[name]['timeGapsWithClockRejectionsBetween']=int(((gaps.to_numpy()[1:])&(n>0)).sum())
flow=json.loads(Path(r'D:\Project\nifty\nifty\tmp\dec31-liveflow.json').read_text(encoding='utf-8-sig'))
report['flowWindowSample']=[{k:s.get(k) for k in ['windowSeconds','observationCount','coverage','dataQuality','missingReason']} for s in flow['statistics']]
(out/'depth-gap-diagnosis.json').write_text(json.dumps(report,indent=2,default=str));print(json.dumps(report,default=str))
