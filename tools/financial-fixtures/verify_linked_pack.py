from pathlib import Path
from decimal import Decimal as D
import json, urllib.request, zipfile, hashlib
from pypdf import PdfReader
ROOT=Path(__file__).resolve().parents[2];PACK=ROOT/'output/pdf/linked-financial-fixtures-v4'
BASE='http://localhost:5264/api/lease-feasibility'
def post(path,body):
 req=urllib.request.Request(BASE+path,json.dumps(body).encode(),headers={'Content-Type':'application/json'})
 with urllib.request.urlopen(req,timeout=30) as response:return json.load(response)
results=[]
for g in 'ABCDE':
 folder=PACK/f'Grade_{g}';expected=json.loads((folder/'expected.json').read_text());mapped={}
 for kind in ['bank','crib','salary']:
  if kind=='salary':
   pdf=PdfReader(folder/f'Grade_{g}_Salary_Slips.pdf');text='\n'.join(p.extract_text() for p in pdf.pages)
   payload={'kind':kind,'fileName':f'Grade_{g}_Salary_Slips.pdf','text':text,'pagesRead':6,'totalPages':6,'isComplete':True,'pageNumbers':list(range(1,7)),'tables':[],'fields':{},'reviewReasons':[]}
  else:payload=json.loads((folder/f'{kind}_mapping_input.json').read_text())
  result=post('/documents/map',payload);mapped[kind]=result['fields']
  for field in (['income','balance','overdrafts','consistency'] if kind=='bank' else ['grade','debt','defaultHistory'] if kind=='crib' else ['income']):
   assert field in result['fields'],(g,kind,'missing',field,result['reviewReasons'])
   actual=result['fields'][field];want=expected['expected_fields'][field]
   assert (actual==want if field in ['grade','defaultHistory'] else D(actual)==D(want)),(g,kind,field,actual,want)
 b=mapped['bank'];c=mapped['crib']
 assessment=post('/assessment',{'income':float(b['income']),'balance':float(b['balance']),'debt':float(c['debt']),'lease':float(expected['requested_lease_payment_lkr']),'consistency':float(b['consistency']),'overdrafts':int(b['overdrafts']),'grade':c['grade'],'defaultHistory':c['defaultHistory']=='true','confirmed':True})
 assert assessment['grade']==expected['expected_assessment']['lease_grade'],(g,assessment)
 assert D(str(assessment['scoreBreakdown']['totalScore']))==D(str(expected['expected_assessment']['total_score']))
 results.append({'scenario':g,'source_table_mapping':'passed','bank_salary_crib_reconciliation':'passed','monthly_debt_lkr':c['debt'],'grade':assessment['grade'],'score':assessment['scoreBreakdown']['totalScore'],'live_azure_ocr':'not yet tested'})
verification={'method':'Exact source tables plus PDF-extracted text mapped and scored by the running application API; this is not Azure OCR evidence.','results':results}
(PACK/'verification.json').write_text(json.dumps(verification,indent=2));print(json.dumps(verification,indent=2))
