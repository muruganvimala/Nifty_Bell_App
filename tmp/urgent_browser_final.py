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
        call('Page.navigate',url='http://127.0.0.1:4200/bel-intelligence')
        for _ in range(150):
            if js("!!document.querySelector('.modes button')"):break
            time.sleep(.2)
        js("[...document.querySelectorAll('.modes button')].find(b=>b.textContent.trim()==='Live').click()")
        time.sleep(4)
        js("(()=>{const s=document.querySelector('#horizon');s.value='1';s.dispatchEvent(new Event('change',{bubbles:true}));})()")
        time.sleep(2)
        evidence=[dict(case='one-minute-live',text=js("document.querySelector('.decision').innerText"))]
        (OUT/'dashboard-final-1305-minute-blocked.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        js("[...document.querySelectorAll('.tabs button')].find(b=>b.textContent.trim()==='Order flow').click()")
        time.sleep(4)
        evidence.append(dict(case='live-order-book',text=js("document.body.innerText").split('Order imbalance')[-1][:2200]))
        call('Runtime.evaluate',expression="document.querySelector('.tabs').scrollIntoView()")
        (OUT/'dashboard-final-1305-order-flow.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        assert 'OFI\nUnavailable' in evidence[-1]['text'],evidence[-1]['text']
        js("[...document.querySelectorAll('.tabs button')].find(b=>b.textContent.trim()==='Derivatives').click()")
        time.sleep(3)
        text=js("document.body.innerText");assert 'COLLECTOR_DISABLED' in text,text[-2000:]
        evidence.append(dict(case='derivatives',text=text[-2200:]))
        (OUT/'dashboard-final-1305-derivatives.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        js("[...document.querySelectorAll('.tabs button')].find(b=>b.textContent.trim()==='Model review').click()")
        for _ in range(80):
            if js("document.querySelectorAll('bel-minute-evidence tbody tr').length>=10"):break
            time.sleep(.2)
        text=js("document.querySelector('bel-minute-evidence')?.innerText");assert text and 'LightGBM' in text and 'not live or prospective outcomes' in text,text
        assert js("document.querySelectorAll('bel-minute-evidence tbody')[0].children.length")==10
        assert js("document.querySelector('bel-v3-evidence')===null")
        evidence.append(dict(case='minute-review',text=text))
        (OUT/'dashboard-final-1305-minute-review.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        js("(()=>{const s=document.querySelector('#horizon');s.value='3';s.dispatchEvent(new Event('change',{bubbles:true}));})()")
        for _ in range(100):
            if js("document.querySelectorAll('bel-v3-evidence tbody tr').length>=5"):break
            time.sleep(.2)
        text=js("document.querySelector('bel-v3-evidence')?.innerText");assert text and 'SEL-R02-01' in text,text
        assert js("document.querySelector('bel-minute-evidence')===null")
        evidence.append(dict(case='sel-review',text=text))
        (OUT/'dashboard-final-1305-sel-review.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        js("[...document.querySelectorAll('.tabs button')].find(b=>b.textContent.trim()==='System').click()")
        time.sleep(3)
        text=js("document.body.innerText");assert 'Integrity issues requiring review' in text and 'DEGRADED' in text,text[-2200:]
        evidence.append(dict(case='system',text=text[-2200:]))
        (OUT/'dashboard-final-1305-system.png').write_bytes(base64.b64decode(call('Page.captureScreenshot',format='png')['data']))
        (OUT/'browser-final-1305.json').write_text(json.dumps(evidence,indent=2))
        print(json.dumps(evidence))
        call('Browser.close')
    finally:
        try:proc.wait(timeout=3)
        except subprocess.TimeoutExpired:proc.terminate()
