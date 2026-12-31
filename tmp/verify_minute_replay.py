import json,gzip,sys
from pathlib import Path
import numpy as np
import pandas as pd
import requests,websocket
from src.bel_v2.experiments.minute_extension import DEST,labels,evaluate,f
from src.bel_v2.movement.labels import targets
from src.bel_v2.calibration.selective_r02 import clean

OUT=Path(r'D:\Project\nifty\nifty\output\BEL_V3_OneMinute_E2E');OUT.mkdir(exist_ok=True,parents=True)
base='http://127.0.0.1:5193'
plans=json.loads((DEST/'plans.json').read_text());metrics=[];summary=[]
for day in ['2026-12-15','2026-12-16','2026-12-24']:
    close=day+'T10:00:00Z'
    saved=OUT/(day+'-replay.json.gz')
    if saved.exists():
        with gzip.open(saved,'rt',encoding='utf-8') as z:body=json.load(z)
    else:
        r=requests.get(base+'/api/bel/v3/minute-research/session',params={'tradingDate':day},timeout=600);r.raise_for_status();body=r.json()
    features=requests.get(base+'/api/bel/v2/features',params={'asOfUtc':close,'session':'true'},timeout=60);features.raise_for_status();features=features.json()
    predictions=body['predictions'];assert len(features)==len(predictions)
    names=[v['name'] for v in requests.get(base+'/api/bel/v2/features/schema',timeout=10).json()['fields']]
    x=pd.DataFrame([r['values'] for r in features],columns=names,index=pd.to_datetime([r['observationUtc'] for r in features],utc=True))
    assert x.index.is_unique and x.index.is_monotonic_increasing
    good=x.loc[[r['quality']=='VALID' for r in features]]
    frame=good[['close','high','low','priorAtr']].rename(columns={'priorAtr':'atr'}).astype(float)
    original={}
    for unit,value in [('pct',.003),('atr',2)]:
        for side,kind,ix,hit,*_ in targets(frame,1,unit,value):
            if (side,kind) in [('FALL','excursion'),('RISE','excursion'),('VOLATILITY_EXPANSION','range')]:
                original[f'{side}_{kind}_{unit}_1']=pd.Series((hit<=1).astype(int),index=good.index[ix])
    outcomes=labels(good,pd.DataFrame(original))
    success={k:0 for k in plans};unavailable={};valids=[]
    for feature,response in zip(features,predictions):
        t=pd.Timestamp(feature['observationUtc'])
        if response['status']!='RESEARCH_ONLY':
            reason=response['reason'];unavailable[reason]=unavailable.get(reason,0)+len(plans);continue
        assert pd.Timestamp(response['timestampUtc'])==t
        assert pd.Timestamp(response['availableAtUtc'])<=t
        for p in response['predictions']:
            key=p['target'];assert p['modelHash']==plans[key]['modelHash']
            if p['status']!='RESEARCH_ONLY':
                reason=p['reason'];unavailable[reason]=unavailable.get(reason,0)+1;continue
            assert p['calibration']==plans[key]['calibration']['method']
            values=list(p['probabilities'].values());assert all(0<=v<=1 for v in values) and abs(sum(values)-1)<1e-7
            success[key]+=1
            if t in outcomes.index and pd.notna(outcomes.loc[t,key]):
                valids.append(dict(t=t,target=key,y=int(outcomes.loc[t,key]),probabilities=values,raw=list(p['rawProbabilities'].values())))
    assert all(v>0 for v in success.values()),success
    for key in plans:
        records=[v for v in valids if v['target']==key]
        rows=pd.DataFrame(records).set_index('t');rows['h']=1;rows['lead']=1;rows['trend']=good.loc[rows.index,'trend'];rows['session']=day
        from src.bel_v2.experiments.population import group_ids
        rows['group']=group_ids(rows.index,rows.y.to_numpy(),1)
        metrics+=evaluate(rows,np.array(rows.probabilities.tolist()),key,'retrospective_'+day)
    with gzip.open(OUT/(day+'-replay.json.gz'),'wt',encoding='utf-8') as z:json.dump(body,z)
    summary.append(dict(day=day,featureRows=len(features),success=success,unavailable=unavailable,maturedOutcomes=len(valids)))
    pd.DataFrame(clean(metrics)).to_csv(OUT/'outcome-metrics.csv',index=False)
    (OUT/'summary.json').write_text(json.dumps(dict(mode='RETROSPECTIVE_RESEARCH',sessions=summary,signalR=False,decision='NO_TRADE'),indent=2))
    print(json.dumps(summary[-1]),flush=True)

# Exercise the actual SignalR JSON protocol and a caller-only retrospective result.
n=requests.post(base+'/hubs/market/negotiate?negotiateVersion=1',timeout=10);n.raise_for_status()
w=websocket.create_connection('ws://127.0.0.1:5193/hubs/market?id='+n.json()['connectionToken'],suppress_origin=True,timeout=40)
w.send('{"protocol":"json","version":1}\u001e');w.recv()
w.send(json.dumps(dict(type=1,invocationId='1',target='ReplayBelMinute',arguments=['2026-12-24T08:30:00Z']))+'\x1e')
seen=False;complete=False
while not complete:
    for packet in w.recv().split('\x1e'):
        if not packet:continue
        p=json.loads(packet)
        if p.get('target')=='BelMinuteReplayPrediction':
            value=p['arguments'][0];assert value['modelVersion']=='BEL-V3-1M-R01' and value['decision']=='NO_TRADE';seen=True
        if p.get('type')==3:assert 'error' not in p,p;complete=True
w.close();assert seen
pd.DataFrame(clean(metrics)).to_csv(OUT/'outcome-metrics.csv',index=False)
(OUT/'summary.json').write_text(json.dumps(dict(mode='RETROSPECTIVE_RESEARCH',sessions=summary,signalR=seen,decision='NO_TRADE'),indent=2))
print('SignalR verified',flush=True)
