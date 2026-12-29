from pathlib import Path
from decimal import Decimal as D
import json,urllib.request,uuid
ROOT=Path(__file__).resolve().parents[2];PACK=ROOT/'output/pdf/original-style-financial-fixtures-v5';folder=PACK/'Grade_E'
expected=json.loads((folder/'expected.json').read_text());inputs=expected['verified_input_assumptions']
wanted={'income':inputs['AverageMonthlyIncomeLkr'],'balance':inputs['AverageAccountBalanceLkr'],'overdrafts':str(inputs['OverdraftCountInEvidenceWindow']),'debt':inputs['MonthlyDebtObligationsLkr'],'grade':expected['bureau_subgrade']}
report={'synthetic':True,'financial_records_preserved':'A-E source amounts and every daily running balance checked during generation','visual_review':'111 pages rendered; reference-style bank, ten-page CRIB and payroll layouts','live_azure_ocr_grade_E':[],'reviewer_inputs':'Income consistency, default history and requested lease payment remain explicit reviewer inputs; see reviewer-inputs.json.'}
for kind,suffix,fields in [('bank','Bank_Statement',['income','balance','overdrafts']),('crib','CRIB_Report',['debt','grade']),('salary','Salary_Slips',['income'])]:
 file=folder/f'Grade_E_{suffix}.pdf';boundary='fixture-'+uuid.uuid4().hex
 body=(f'--{boundary}\r\nContent-Disposition: form-data; name="kind"\r\n\r\n{kind}\r\n--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="{file.name}"\r\nContent-Type: application/pdf\r\n\r\n').encode()+file.read_bytes()+f'\r\n--{boundary}--\r\n'.encode()
 try:
  req=urllib.request.Request('http://localhost:5264/api/lease-feasibility/documents/extract',body,headers={'Content-Type':f'multipart/form-data; boundary={boundary}'})
  with urllib.request.urlopen(req,timeout=180) as response:data=json.load(response)
  result={'document':kind,'complete':data.get('isComplete',False),'pages_read':data.get('pagesRead'),'total_pages':data.get('totalPages'),'fields':{}}
  for field in fields:
   actual=data.get('fields',{}).get(field);want=wanted[field]
   result['fields'][field]={'actual':actual,'expected':want,'passed':actual is not None and (actual==want if field=='grade' else D(actual)==D(want))}
  result['review_reasons']=data.get('reviewReasons',[])
  (folder/f'{kind}_live_ocr.json').write_text(json.dumps(data,indent=2))
 except Exception as error:result={'document':kind,'complete':False,'error':str(error)}
 report['live_azure_ocr_grade_E'].append(result)
 (PACK/'verification.json').write_text(json.dumps(report,indent=2));print(json.dumps(result),flush=True)
 if not result.get('complete'):break
