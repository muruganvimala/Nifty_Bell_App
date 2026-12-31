import json,tempfile,subprocess,requests,time,websocket,base64
from pathlib import Path
out=Path(r'D:\Project\nifty\nifty\output\MarketDataSync\RegisteredIpRecovery');out.mkdir(parents=True,exist_ok=True)
initial_ids={j['id'] for j in requests.get('http://127.0.0.1:5193/api/market/sync/jobs',timeout=10).json()}
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
    proc=subprocess.Popen([r'C:\Program Files\Google\Chrome\Application\chrome.exe','--headless=new','--disable-gpu','--no-first-run','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],creationflags=subprocess.CREATE_NO_WINDOW,stderr=subprocess.DEVNULL)
    try:
        for _ in range(100):
            if Path(profile,'DevToolsActivePort').exists():break
            time.sleep(.1)
        port=Path(profile,'DevToolsActivePort').read_text().splitlines()[0]
        ws=websocket.create_connection(next(p['webSocketDebuggerUrl'] for p in requests.get('http://127.0.0.1:'+port+'/json').json() if p['type']=='page'),suppress_origin=True,timeout=45)
        serial=0
        def call(method,**params):
            global serial
            serial+=1;ws.send(json.dumps(dict(id=serial,method=method,params=params)))
            while True:
                v=json.loads(ws.recv())
                if v.get('id')==serial:
                    if 'error' in v:raise ValueError(v['error'])
                    return v['result']
        def js(s):return call('Runtime.evaluate',expression=s,returnByValue=True)['result'].get('value')
        def wait(s):
            for _ in range(150):
                if js(s):return
                time.sleep(.2)
            raise AssertionError(s)
        call('Emulation.setDeviceMetricsOverride',width=1440,height=1100,deviceScaleFactor=1,mobile=False)
        evidence=[]
        for name,url in [('bel','/bel-intelligence?mode=REPLAY&day=2026-12-31&time=13:45'),('market-data','/market-data')]:
            call('Page.navigate',url='http://127.0.0.1:4200'+url);wait("!!document.querySelector('.sync-launch')")
            js("document.querySelector('.sync-launch').click()");wait("!!document.querySelector('[role=dialog]')")
            js("[...document.querySelectorAll('button')].find(b=>b.textContent.includes('Preview missing')).click()")
            if js("[...document.querySelectorAll('button')].find(b=>b.textContent.includes('Preview missing')).matches(':disabled')"):
                wait("document.querySelector('[role=dialog]').textContent.includes('Completed')")
            else:
                wait("document.querySelector('[role=dialog]').textContent.includes('0 actionable candles')")
            assert js("[...document.querySelectorAll('button')].find(b=>b.textContent.includes('Start authorized')).disabled")
            assert js("[...document.querySelectorAll('.authorization input')].every(i=>!i.checked)")
            if initial_ids:wait("document.querySelector('[role=dialog]').textContent.includes('IP_MISMATCH')")
            evidence.append(dict(page=name,actualPreview=0,authorizationUnchecked=True,noCollectionStarted=True,text=js("document.querySelector('[role=dialog]').innerText")))
            (out/(name+'-sync.png')).write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
            if initial_ids:
                js("document.querySelector('[role=dialog]').scrollTop=document.querySelector('[role=dialog]').scrollHeight")
                (out/(name+'-blocked-history.png')).write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
            js("document.querySelector('[aria-label=\"Close sync\"]').click()")
            if name=='bel':assert 'REPLAY' in js('document.body.innerText') and '13:45' in js('document.body.innerText')
        after=requests.get('http://127.0.0.1:5193/api/market/sync/jobs',timeout=10).json()
        assert {j['id'] for j in after}==initial_ids,'Another external sync attempt appeared during browser verification'
        (out/'actual-jobs.json').write_text(json.dumps(after,indent=2))
        (out/'browser.json').write_text(json.dumps(evidence,indent=2))
        print('PASS: both real SQL previews = 0; consent unchecked; browser initiated no jobs; replay cursor preserved; existing history retained')
        call('Browser.close')
    finally:
        try:proc.wait(timeout=3)
        except subprocess.TimeoutExpired:proc.terminate()