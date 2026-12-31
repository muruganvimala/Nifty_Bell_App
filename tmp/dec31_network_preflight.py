"""Read-only network/configuration comparison. Prints presence/match booleans only."""
import os,json,ipaddress,xml.etree.ElementTree as ET
from pathlib import Path
import requests
root=Path(r'D:\Project\nifty\nifty');config={}
def flatten(obj,prefix=''):
    for key,value in obj.items():
        name=prefix+key
        if isinstance(value,dict):flatten(value,name+':')
        else:config[name.lower()]=value
for file in ['appsettings.json','appsettings.Development.json']:
    flatten(json.loads((root/'nifty'/file).read_text(encoding='utf-8-sig')))
secret_id=ET.parse(root/'nifty/NseMcpApi.csproj').findtext('.//UserSecretsId')
flatten(json.loads((Path(os.environ['APPDATA'])/'Microsoft/UserSecrets'/secret_id/'secrets.json').read_text(encoding='utf-8-sig')))
for name,value in os.environ.items():config[name.replace('__',':').lower()]=value
def first(*keys):return next((config[k.lower()] for k in keys if config.get(k.lower())),None)
network=first('MarketData:AngelOne:ClientPublicIp','MarketData:AngelOne:PublicIp','SmartApi:ClientPublicIp')
report=dict(credentials={k:('PRESENT' if first('MarketData:AngelOne:'+k,'SmartApi:'+k) else 'MISSING') for k in ['ApiKey','ClientCode','Pin','TotpSecret']},configuredPublicIp='PRESENT' if network else 'MISSING')
try:
    response=requests.get('https://api.ipify.org',timeout=10);response.raise_for_status()
    actual=ipaddress.ip_address(response.text.strip());configured=ipaddress.ip_address(network)
    report.update(observedIPv4=actual.version==4,configuredIPv4=configured.version==4,configuredMatchesObserved=actual==configured)
except Exception as error:report['networkCheck']='CANNOT_VERIFY_'+type(error).__name__
(root/'output/Dec31_Urgent_Recovery/network-preflight.json').write_text(json.dumps(report,indent=2))
print(json.dumps(report))
