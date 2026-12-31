import requests,json
from pathlib import Path
base='http://127.0.0.1:5193/api/market/sync';out=Path(r'D:\Project\nifty\nifty\output\MarketDataSync')
checks=[]
for name,path,body,headers,expected in [
    ('missing consent','/jobs',{'authorized':False,'registeredIpConfirmed':False},{},400),
    ('foreign origin','/jobs',{'authorized':True,'registeredIpConfirmed':True},{'Origin':'https://foreign.invalid'},403),
    ('unsupported pair','/preview',{'range':'Today','series':[{'symbol':'NIFTY','interval':1}]},{},400)]:
    r=requests.post(base+path,json=body,headers=headers,timeout=15);assert r.status_code==expected,(name,r.status_code)
    checks.append(dict(name=name,httpStatus=r.status_code,body=r.json()))
status=requests.get(base+'/status',timeout=15).json();jobs=requests.get(base+'/jobs',timeout=15).json()
assert status['activeJob'] is None and status['startupDetectionOnly'] is True and status['startupCoverage']['actionable']==233
assert all(j['state']=='Blocked' and 'IP_MISMATCH' in j['diagnostic'] for j in jobs)
report=dict(checks=checks,startupActionable=status['startupCoverage']['actionable'],jobCount=len(jobs),activeJob=status['activeJob'],states=[j['state'] for j in jobs],noAuthorizedJobSubmittedByTest=True)
(out/'api-verification.json').write_text(json.dumps(report,indent=2));(out/'runtime-status.json').write_text(json.dumps(report,indent=2))
print(json.dumps({k:v for k,v in report.items() if k!='checks'}))
