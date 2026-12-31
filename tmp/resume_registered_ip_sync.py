import requests,json,time
from pathlib import Path
out=Path(r'D:\Project\nifty\nifty\output\MarketDataSync\RegisteredIpRecovery')
before=json.loads((out/'before.json').read_text());job_id=before['jobId'];base='http://127.0.0.1:5193/api/market/sync'
# Exactly one resume submission. Never resubmit a failed HTTP request.
r=requests.post(base+'/jobs/'+job_id+'/resume',json={'authorized':True,'registeredIpConfirmed':True},timeout=30)
(out/'resume-response.json').write_text(json.dumps({'httpStatus':r.status_code,'body':r.json()},indent=2));r.raise_for_status()
deadline=time.monotonic()+900
with (out/'progress.jsonl').open('a') as log:
    while time.monotonic()<deadline:
        jobs=requests.get(base+'/jobs',timeout=15).json();job=next(j for j in jobs if j['id']==job_id)
        log.write(json.dumps(job)+'\n');log.flush()
        if not job['active']:
            (out/'final-job.json').write_text(json.dumps(job,indent=2))
            print(json.dumps({k:job.get(k) for k in ['id','state','results','research','diagnostic']},indent=2));break
        time.sleep(10)
    else:
        print('Background job remains active; persistent application checkpoints and progress log retained. No resubmission.')
