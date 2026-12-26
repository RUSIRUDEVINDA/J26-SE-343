"""Consolidate existing realistic fixtures; remove superseded financial output packs."""
from pathlib import Path
from decimal import Decimal as D, ROUND_HALF_UP
import json,shutil
from pypdf import PdfReader
ROOT=Path(__file__).resolve().parents[2]
PDF=ROOT/'output/pdf'
DEST=PDF/'scenarios'
SOURCE=PDF/'original-style-financial-fixtures-v5'
SCENARIOS=[('A','01_A_Pass_FastTrack','pass-complete'),('B','02_B_Proceed','pass-complete'),('C','03_C_Manual_Review','pass-complete'),('D','04_D_Escalate','fail-financial-review'),('E','05_E_Fail_Reject','fail-financial-review')]
manifest=[]
for letter,name,proposal in SCENARIOS:
 folder=DEST/name;folder.mkdir(parents=True,exist_ok=True)
 src=SOURCE/f'Grade_{letter}'
 if src.exists():
  for kind,new in [('Bank_Statement','Bank_Statement.pdf'),('CRIB_Report','CRIB_Report.pdf'),('Salary_Slips','Salary_Slips.pdf')]:
   shutil.copy2(src/f'Grade_{letter}_{kind}.pdf',folder/new)
  shutil.copy2(src/'expected.json',folder/'Expected_Results.json')
 data=json.loads((folder/'Expected_Results.json').read_text());a=data['verified_input_assumptions'];g=data['scenario_id']
 payload=json.loads((ROOT/f'StateLandGovernance.Web/public/proposal-samples/{proposal}.json').read_text())
 payload['applicationId']='TEST-APP-'+g
 payload['facts'].update(applicantName=f'TEST NIMAL PERERA {g}',nic=data['identity'],address='10 EXAMPLE LANE, TEST CITY, SRI LANKA (fictional)')
 payload['sampleNotice']+=f' Paired financial scenario {g}: expected project assessment {data["expected_result"]["lease_grade"]}/{data["expected_result"]["total_score"]}; project business profit is a separate calculation.'
 (folder/'Proposal_Generation.json').write_text(json.dumps(payload,indent=2)+'\n')
 for kind,n in [('Bank_Statement',6),('CRIB_Report',10),('Salary_Slips',6)]:
  reader=PdfReader(folder/(kind+'.pdf'));assert len(reader.pages)==n
  text='\n'.join(p.extract_text() or '' for p in reader.pages)
  assert all('SYNTHETIC' in p.extract_text() for p in reader.pages)
  assert f'TEST NIMAL PERERA {g}' in text and data['identity'] in text
 months=data['bank_statement_months'];daily=[]
 for month in months:
  running=D(month['opening_lkr']);income=D(0)
  for t in month['transactions']:
   running+=D(t['credit_lkr'])-D(t['debit_lkr']);assert running==D(t['balance_lkr'])
   if t['classification']=='qualifying_income':income+=D(t['credit_lkr'])
  assert income==D(a['AverageMonthlyIncomeLkr']) and running==D(month['closing_lkr'])
  daily.extend(map(D,month['daily_closing_balances_lkr']))
 assert (sum(daily)/len(daily)).quantize(D('.01'),rounding=ROUND_HALF_UP)==D(a['AverageAccountBalanceLkr'])
 (folder/'README.md').write_text(f'''# Scenario {g}: {data['expected_result']['action']}

All three PDFs use realistic layouts with fictional applicant {g}. They are synthetic test documents, not issued by a bank, employer or CRIB.

1. Upload Bank_Statement.pdf as bank, CRIB_Report.pdf as CRIB, and Salary_Slips.pdf as salary. Keep all three from this folder together; wait for all pages to complete.
2. Review extraction against Expected_Results.json. Monthly income LKR {a['AverageMonthlyIncomeLkr']}; balance LKR {a['AverageAccountBalanceLkr']}; debt LKR {a['MonthlyDebtObligationsLkr']}; CRIB-style subgrade {data['bureau_subgrade']}. Salary matches bank salary credits; do not add it a second time.
3. Manually enter requested monthly lease LKR {a['RequestedMonthlyLeasePaymentLkr']}. Income consistency {a['IncomeConsistencyRatio']} and default history {a['HasDefaultHistory']} are explicit synthetic reviewer assumptions, not guessed missing values. Overdraft count {a['OverdraftCountInEvidenceWindow']}.
4. Confirm evidence and assess. Expected project grade {data['expected_result']['lease_grade']}, score {data['expected_result']['total_score']}, action {data['expected_result']['action']}. These are research scorer results, not government decisions.
5. Upload Proposal_Generation.json in the proposal generator. The fictional name/ID/address match the reports. Review all answers and budget before generating. The proposal's projected business estimates are separate from personal salary and assessment. No automatic official pass/fail classification exists.

Bank 6 pages; CRIB-style report 10 pages; salary slips 6 pages. Layout and ground-truth arithmetic checked; live OCR accuracy for this organised pack is not claimed verified.
''')
 manifest.append({'folder':name,'scenario':g,'score':data['expected_result']['total_score'],'grade':data['expected_result']['lease_grade'],'action':data['expected_result']['action'],'pdf_pages':22})
extra=DEST/'06_Proposal_Validation';extra.mkdir(exist_ok=True)
for name in ['fail-missing-answers','fail-invalid-budget']:
 payload=json.loads((ROOT/f'StateLandGovernance.Web/public/proposal-samples/{name}.json').read_text())
 payload['facts'].update(applicantName='TEST NIMAL PERERA A1',nic='TEST-ID-A1',address='10 EXAMPLE LANE, TEST CITY, SRI LANKA (fictional)');payload['applicationId']='TEST-APP-A1'
 (extra/(name+'.json')).write_text(json.dumps(payload,indent=2)+'\n')
(extra/'README.md').write_text('Optional proposal-only validation cases. Reuse scenario 01 A financial documents if needed; no duplicate PDFs are stored here. Missing answers imports but generates five missing-field flags. Invalid budget rejects the JSON upload and keeps the existing form unchanged. These do not test government approval.\n')
(DEST/'README.md').write_text('# Financial and proposal test scenarios\n\nEach A-E folder contains exactly one realistic-layout bank PDF, CRIB-style PDF and six-month salary-slip PDF, a matching Proposal_Generation.json, Expected_Results.json and short instructions. All documents remain clearly synthetic. No official logos or signatures.\n\n| Folder | Score | Expected action |\n|---|---:|---|\n'+''.join(f'| {r["folder"]} | {r["score"]} | {r["action"]} |\n' for r in manifest)+'\n06_Proposal_Validation contains optional invalid/missing-answer JSON tests only. Do not mix different applicant folders. Live OCR must be checked separately. Presentation and Department-form exports are retained outside this financial directory. Old duplicate packs, ZIPs and financial archives have been removed.\n')
(DEST/'verification.json').write_text(json.dumps({'synthetic':True,'bank_salary_identity_and_income_checked':True,'running_balances_checked':True,'live_ocr_tested':False,'scenarios':manifest},indent=2))
# Retain authored generator source outside output before removing obsolete generated packs.
legacy=ROOT/'tools/financial-fixtures/legacy-layouts';legacy.mkdir(exist_ok=True)
for path in PDF.rglob('*.py'):
 target=legacy/path.relative_to(PDF);target.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(path,target)
# All contents below are explicitly superseded financial outputs, never app code or other artifacts.
for path in list(PDF.iterdir()):
 if path==DEST:continue
 if path.is_dir():shutil.rmtree(path)
 else:path.unlink()
print(json.dumps(manifest,indent=2));print('Kept five realistic scenario sets and proposal validation cases; removed superseded financial output packs.')
