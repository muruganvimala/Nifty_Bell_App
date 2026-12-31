import json,tempfile,subprocess,requests,time,websocket,base64
from pathlib import Path
OUT=Path(r'D:\Project\nifty\nifty\output\BEL_V3_OneMinute_E2E')
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
    proc=subprocess.Popen([r'C:\Program Files\Google\Chrome\Application\chrome.exe','--headless=new','--disable-gpu','--no-first-run','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],creationflags=subprocess.CREATE_NO_WINDOW,stderr=subprocess.DEVNULL)
    try:
        for _ in range(100):
            if Path(profile,'DevToolsActivePort').exists():break
            time.sleep(.1)
        port=Path(profile,'DevToolsActivePort').read_text().splitlines()[0]
        ws=websocket.create_connection(next(p['webSocketDebuggerUrl'] for p in requests.get('http://127.0.0.1:'+port+'/json').json() if p['type']=='page'),suppress_origin=True,timeout=60)
        def call(method,**params):
            ws.send(json.dumps(dict(id=1,method=method,params=params)))
            while True:
                v=json.loads(ws.recv())
                if v.get('id')==1:
                    if 'error' in v:raise ValueError(v['error'])
                    return v['result']
        def js(s):return call('Runtime.evaluate',expression=s,returnByValue=True)['result'].get('value')
        call('Emulation.setDeviceMetricsOverride',width=1440,height=1100,deviceScaleFactor=1,mobile=False)
        call('Page.navigate',url='http://localhost:4200/bel-intelligence?mode=REPLAY&day=2026-12-24&time=14:00')
        for _ in range(100):
            if js("!!document.querySelector('.decision .pairs')"):break
            time.sleep(.2)
        evidence=[]
        for horizon in [1,3,5]:
            js(f"(()=>{{const s=document.querySelector('#horizon');s.value='{horizon}';s.dispatchEvent(new Event('change',{{bubbles:true}}));return true;}})()")
            for _ in range(100):
                ready=js("(()=>{const s=document.querySelector('.decision');return s&&!s.textContent.includes('Scoring')&&(s.textContent.includes('BEL-V3-1M-R01')||!!s.querySelector('.pairs'));})()")
                if ready:break
                time.sleep(.2)
            text=js("document.querySelector('.decision').innerText")
            assert ('BEL-V3-1M-R01' if horizon==1 else 'SEL-R02-01') in text,text
            assert 'NO_TRADE' in text
            if horizon==1:assert 'DOWN' in text and 'SIDEWAYS' in text and 'UP' in text,text
            evidence.append(dict(horizon=horizon,text=text))
            (OUT/f'dashboard-{horizon}m.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        js("(()=>{const s=document.querySelector('#horizon');s.value='1';s.dispatchEvent(new Event('change',{bubbles:true}));return true;})()")
        time.sleep(2)
        js("(()=>{const s=document.querySelector('#target');s.value='recovery_pct_1';s.dispatchEvent(new Event('change',{bubbles:true}));return true;})()")
        time.sleep(.3)
        text=js("document.querySelector('.decision').innerText");assert 'NO_QUALIFYING_PRECEDING_DECLINE' in text,text
        (OUT/'dashboard-unavailable.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        evidence.append(dict(case='unavailable_recovery',text=text))
        (OUT/'browser.json').write_text(json.dumps(evidence,indent=2));print('Browser verified 1m,3m,5m and unavailable recovery')
        call('Browser.close')
    finally:
        try:proc.wait(timeout=3)
        except subprocess.TimeoutExpired:proc.terminate()
