"""Live API regression using labelled ground-truth inputs, not an OCR accuracy test."""
from pathlib import Path
import json,urllib.request,urllib.error,copy
ROOT=Path(__file__).resolve().parents[2]
BASE='http://localhost:5264/api/lease-feasibility/proposals/'
def post(action,payload):
 req=urllib.request.Request(BASE+action,data=json.dumps(payload).encode(),headers={'Content-Type':'application/json'})
 with urllib.request.urlopen(req,timeout=45) as response:return json.load(response)
results=[];first=None
for folder in sorted((ROOT/'output/pdf/scenarios').glob('0[1-5]_*')):
 payload=json.loads((folder/'Proposal_Generation.json').read_text())
 payload={key:value for key,value in payload.items() if key not in ('schemaVersion','sampleNotice')}
 expected=json.loads((folder/'Expected_Results.json').read_text());a=expected['verified_input_assumptions']
 payload['reviewedFinancials']={'income':float(a['AverageMonthlyIncomeLkr']),'balance':float(a['AverageAccountBalanceLkr']),'debt':float(a['MonthlyDebtObligationsLkr']),'lease':float(a['RequestedMonthlyLeasePaymentLkr']),'consistency':float(a['IncomeConsistencyRatio']),'overdrafts':a['OverdraftCountInEvidenceWindow'],'grade':expected['bureau_subgrade'],'defaultHistory':a['HasDefaultHistory'],'confirmed':True,'documents':[{'fileName':name,'kind':kind,'pagesRead':pages,'totalPages':pages,'isComplete':True} for name,kind,pages in [('Bank_Statement.pdf','bank',6),('CRIB_Report.pdf','crib',10),('Salary_Slips.pdf','salary',6)]],'fieldSources':{'income':'Synthetic ground-truth fixture; not live OCR.'}}
 review=post('review',payload)
 assert review['snapshot']['grade']==expected['expected_result']['lease_grade']
 assert review['snapshot']['score']==expected['expected_result']['total_score']
 draft=post('generate',payload)
 assert draft['consistencyReview']==review and len(draft['sections'])==14
 assert 'User-confirmed financial consistency review' in draft['text']
 preview=post('export/preview',{'text':draft['text']})
 assert 'OWN_FUNDING_NOT_VERIFIED' in preview['html']
 if folder.name.startswith('05'):assert 'PERSONAL_LEASE_CAPACITY_EXCEEDED' in [f['code'] for f in review['findings']]
 if first is None:first=copy.deepcopy(payload)
 results.append({'scenario':expected['scenario_id'],'score':review['snapshot']['score'],'status':review['status'],'checks':[f['code'] for f in review['findings']]})
# High personal grade must not conceal a loss-making project.
p=copy.deepcopy(first);p['budget']['monthlySales']=100000
r=post('review',p);assert r['snapshot']['grade']=='A' and any(f['code']=='PROJECT_NO_OPERATING_SURPLUS' for f in r['findings'])
p=copy.deepcopy(first);p['budget']['monthlyLeasePayment']=120000
r=post('review',p);codes=[f['code'] for f in r['findings']];assert 'LEASE_PAYMENT_MISMATCH' in codes and 'PROPOSED_LEASE_CAPACITY_EXCEEDED' in codes
p=copy.deepcopy(first);p['reviewedFinancials']=None
assert post('review',p)['snapshot'] is None
p=copy.deepcopy(first);p['reviewedFinancials']['documents'][0]['isComplete']=False
try:post('review',p);raise AssertionError('Incomplete extraction accepted')
except urllib.error.HTTPError as error:assert error.code==400
out=ROOT/'tmp/proposal-consistency-verification.json';out.parent.mkdir(exist_ok=True)
out.write_text(json.dumps({'live_ocr_tested':False,'synthetic_fixture_inputs':True,'scenarios':results,'strong_applicant_loss_detected':True,'lease_mismatch_detected':True,'missing_evidence_not_invented':True,'incomplete_document_rejected':True,'generation_and_export_preview_checked':True},indent=2))
for row in results:print(row['scenario'],row['score'],row['status'])
print('5 scenarios plus loss/mismatch/missing/incomplete checks passed; no OCR provider called.')
