from pathlib import Path
import json, urllib.request, urllib.error, uuid
from decimal import Decimal as D
ROOT=Path(__file__).resolve().parents[2];PACK=ROOT/'output/pdf/linked-financial-fixtures-v4';grade='E';folder=PACK/f'Grade_{grade}'
expected=json.loads((folder/'expected.json').read_text());results=[]
for kind,suffix in [('bank','Bank_Statement'),('crib','CRIB_Report'),('salary','Salary_Slips')]:
 file=folder/f'Grade_{grade}_{suffix}.pdf';boundary='fixture-'+uuid.uuid4().hex
 body=(f'--{boundary}\r\nContent-Disposition: form-data; name="kind"\r\n\r\n{kind}\r\n--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{file.name}"\r\nContent-Type: application/pdf\r\n\r\n').encode()+file.read_bytes()+f'\r\n--{boundary}--\r\n'.encode()
 req=urllib.request.Request('http://localhost:5264/api/lease-feasibility/documents/extract',body,headers={'Content-Type':f'multipart/form-data; boundary={boundary}'})
 try:
  with urllib.request.urlopen(req,timeout=180) as response:data=json.load(response)
  checks={}
  for field in (['income','balance','consistency','overdrafts'] if kind=='bank' else ['debt','grade','defaultHistory'] if kind=='crib' else ['income']):
   actual=data.get('fields',{}).get(field);wanted=expected['expected_fields'][field]
   checks[field]={'actual':actual,'expected':wanted,'passed':actual is not None and (actual==wanted if field in ['grade','defaultHistory'] else D(actual)==D(wanted))}
  record={'document':kind,'complete':data.get('isComplete',False),'pages_read':data.get('pagesRead'),'total_pages':data.get('totalPages'),'fields':checks,'review_reasons':data.get('reviewReasons',[]),'batches':data.get('batches',[])}
  (folder/f'{kind}_live_ocr.json').write_text(json.dumps(data,indent=2))
 except Exception as error:record={'document':kind,'complete':False,'error':str(error)}
 results.append(record);print(json.dumps(record),flush=True)
 verification=json.loads((PACK/'verification.json').read_text());verification['live_azure_ocr_grade_E']=results
 verification['results'][-1]['live_azure_ocr']='passed' if len(results)==3 and all(r.get('complete') and all(c['passed'] for c in r['fields'].values()) for r in results) else 'incomplete or fields require review'
 (PACK/'verification.json').write_text(json.dumps(verification,indent=2))
 if not record.get('complete'):break
