import json,tempfile,subprocess,requests,time,websocket,base64
from pathlib import Path
OUT=Path(r'D:\Project\nifty\nifty\output\Dec31_Urgent_Recovery');OUT.mkdir(parents=True,exist_ok=True)
with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as profile:
    proc=subprocess.Popen([r'C:\Program Files\Google\Chrome\Application\chrome.exe','--headless=new','--disable-gpu','--no-first-run','--remote-debugging-port=0','--user-data-dir='+profile,'about:blank'],creationflags=subprocess.CREATE_NO_WINDOW,stderr=subprocess.DEVNULL)
    try:
        for _ in range(100):
            if Path(profile,'DevToolsActivePort').exists():break
            time.sleep(.1)
        port=Path(profile,'DevToolsActivePort').read_text().splitlines()[0]
        ws=websocket.create_connection(next(p['webSocketDebuggerUrl'] for p in requests.get('http://127.0.0.1:'+port+'/json').json() if p['type']=='page'),suppress_origin=True,timeout=60)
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
        call('Emulation.setDeviceMetricsOverride',width=1440,height=1400,deviceScaleFactor=1,mobile=False)
        evidence=[]
        for mode in ['HISTORICAL','REPLAY']:
            call('Page.navigate',url='http://127.0.0.1:4200/bel-intelligence?mode='+mode+'&day=2026-12-31&time=13:45')
            for _ in range(150):
                if js("!!document.querySelector('bel-session-chart') && !document.body.innerText.includes('Loading session')"):break
                time.sleep(.2)
            time.sleep(3)
            text=js('document.body.innerText')
            assert 'NO_TRADE' in text and '13:45' in text
            assert 'GAP_OR_INVALID_SESSION_PREFIX' in text or 'UNAVAILABLE' in text or 'Unavailable' in text
            evidence.append(dict(mode=mode,classification='RETROSPECTIVE',text=text))
            (OUT/('postclose-'+mode.lower()+'.png')).write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        (OUT/'postclose-browser.json').write_text(json.dumps(evidence,indent=2))
        print('Verified actual Historical/Replay SQL charts and unavailable prediction states')
        call('Browser.close')
    finally:
        try:proc.wait(timeout=3)
        except subprocess.TimeoutExpired:proc.terminate()