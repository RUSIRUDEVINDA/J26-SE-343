"""Realistic reference-layout, fictional pass/fail bank and bureau fixtures."""
from pathlib import Path
from decimal import Decimal as D, ROUND_HALF_UP
import json,types,shutil,zipfile
from pypdf import PdfReader
ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'output/pdf/pass-fail-realistic-financial-pack'
OUT.mkdir(parents=True,exist_ok=True)
reference=ROOT/'output/pdf/grade-complete-specimen-v3/generate.py'
source=reference.read_text()
source='\n'.join(line for line in source.splitlines() if 'c.translate(298,388)' not in line)
source=source.replace("'STO TEST LENDER A'", "'LOAN REPAY TEST-FAC-'+g+'-1'").replace("'STO TEST LENDER B'", "'LOAN REPAY TEST-FAC-'+g+'-2'")
source=source.replace("['Score','Risk Grade','Trend','Probability of Default'],[['N/A' if score is None else score,g,'Stable','N/A' if pd is None else f'{pd:.2f}% (synthetic)']],[118,118,118,195]", "['Probability of Default','Score','Risk Grade','Trend'],[['N/A' if pd is None else f'{pd:.2f}%', 'N/A' if score is None else score,g,'Stable']],[195,118,118,118]")
source=source.replace("fields=[('Institution Category'", "fields=[('Facility ID','facility_id'),('Institution Category'")
source=source.replace("rows.extend([['Last Update Date'", "rows.extend([['Next Payment Due','29-Oct-2026','29-Oct-2026'],['Last Update Date'")
source=source.replace("rows,[253,148,148],18,7)", "rows,[253,148,148],18,8)")
module=types.ModuleType('pass_fail_layout');module.__file__=str(reference)
exec(compile(source,str(reference),'exec'),module.__dict__)
module.ROOT=OUT
checks=[]
for letter,label,proposal in [('A','PASS_strong_applicant','pass-complete'),('E','FAIL_weak_applicant','fail-financial-review')]:
 data=json.loads((ROOT/f'output/pdf/A-E-financial-scenarios/Grade_{letter}/expected.json').read_text())
 g=data['scenario_id'];a=data['verified_input_assumptions']
 months,average=module.bank(g,D(a['AverageMonthlyIncomeLkr']),D(a['MonthlyDebtObligationsLkr']),D(data['bank_statement_months'][0]['opening_lkr']))
 module.crib(g,data['bureau_score'],data['bureau_probability_of_default_percent'],data['credit_facilities'],max(f['ndia'] for f in data['credit_facilities']))
 folder=OUT/label;folder.mkdir(exist_ok=True)
 (OUT/g/'bank_statement.pdf').replace(folder/'Bank_Statement_Apr-Sep_2026.pdf')
 (OUT/g/'crib_report.pdf').replace(folder/'CRIB_Style_Consumer_Report.pdf')
 (OUT/g).rmdir()
 assert average==D(a['AverageAccountBalanceLkr'])
 for month in months:
  running=D(month['opening_lkr'])
  for tx in month['transactions']:
   running+=D(tx['credit_lkr'])-D(tx['debit_lkr']);assert running==D(tx['balance_lkr'])
  assert running==D(month['closing_lkr'])
  loans=[t for t in month['transactions'] if t['classification']=='debt_payment']
  for tx,fac in zip(loans,data['credit_facilities']):
   assert fac['facility_id'] in tx['particulars'] and D(tx['debit_lkr'])==D(fac['installment'])
 for name,count in [('Bank_Statement_Apr-Sep_2026.pdf',6),('CRIB_Style_Consumer_Report.pdf',10)]:
  pdf=PdfReader(folder/name);assert len(pdf.pages)==count
  assert all('SYNTHETIC' in p.extract_text() for p in pdf.pages)
 proposal_data=json.loads((ROOT/f'StateLandGovernance.Web/public/proposal-samples/{proposal}.json').read_text())
 proposal_data['facts'].update(applicantName=f'TEST NIMAL PERERA {g}',address='10 EXAMPLE LANE, TEST CITY, SRI LANKA (fictional)',nic=data['identity'])
 proposal_data['applicationId']='TEST-APP-'+g
 (folder/'Proposal_Answers.json').write_text(json.dumps(proposal_data,indent=2))
 data['bank_statement_months']=months
 data['reviewer_note']='Synthetic assumptions: confirm income consistency and default-history interpretation; enter requested lease payment separately. Not official approval. Proposal demo name, identifier and address match these synthetic reports; no real identity verification is implied.'
 (folder/'Expected_Results.json').write_text(json.dumps(data,indent=2))
 checks.append({'folder':label,'bank_pages':6,'crib_pages':10,'bank_running_balances_verified':True,'facility_repayments_linked':True,'average_bank_balance':str(average),'expected_result':data['expected_result']})
(OUT/'README.md').write_text('''# New realistic pass / fail upload pack

Fictional institutions and applicants. Not issued by a bank or CRIB. No official logos, signatures or certification. Test identification stays in the header/footer, outside table cells.

## Layouts
Bank: six monthly statement pages, postal address block, account details, 25+ transaction rows each month, debit/credit columns, running balances, brought/carried-forward balances, totals and page numbers.
CRIB-style: ten-page consumer report following the reference specimen structure: dashboard, identity, assigned bureau score/subgrade, credit-facility summaries, facility matrix, payment history, closed facilities, relations, inquiries, disputes, cheque and other service information, code legends and explanations. Facility IDs link to the bank repayment entries. Bureau score values are fictional, not an official calibration.

## Upload procedure
1. Start a fresh financial-review session for each scenario. Upload BOTH PDFs from ONE folder; select bank / CRIB types correctly. These bank PDFs contain six salary credits, so a payslip is not included in this replacement pack.
2. Process every page. Read extracted evidence and correct mapping errors; full OCR/automatic mapping is not claimed verified for these new layouts.
3. Review the expected input values below and in Expected_Results.json. Consistency and default interpretation are explicit synthetic reviewer assumptions, not official report metrics. Do not treat missing extraction as zero.
4. Enter proposed lease LKR 20,000 manually, confirm the evidence, and assess.
5. Proposal_Answers.json is a fictional scenario starter. Its fictional applicant name, ID and address match the paired reports. It does not import financial confirmation. Strong personal finances do not prove project viability.

| Input | PASS_strong_applicant | FAIL_weak_applicant |
|---|---:|---:|
| Monthly salary/income | 200000 | 80000 |
| Average daily bank balance | 162918.03 | 29393.44 |
| Existing monthly installments | 20000 | 40000 |
| Requested lease (manual input) | 20000 | 20000 |
| Income consistency (reviewer assumption) | 1 | 1 |
| Overdraft count in evidence | 0 | 0 |
| CRIB-style subgrade | A1 | E1 |
| Default history (review) | false | true |
| Expected project score / action | 100, A, FastTrack | 0, E, Reject |

PASS/FAIL are project test expectations, not government approval decisions. The loss-making proposal can still generate a draft. No original statement or genuine bureau report is altered. The old linked v4 pack is superseded and moved to output/pdf/archive/.
''')
(OUT/'verification.json').write_text(json.dumps({'synthetic':True,'visual_review':'See rendered preview pages; arithmetic checks are separate from OCR','live_ocr_tested':False,'checks':checks},indent=2))
with zipfile.ZipFile(OUT.with_suffix('.zip'),'w',zipfile.ZIP_DEFLATED) as z:
 for path in sorted(OUT.rglob('*')):
  if path.is_file():z.write(path,path.relative_to(OUT.parent))
print('Created',OUT,'and ZIP; 4 PDFs, 32 pages; all balances and linked installments verified.')
