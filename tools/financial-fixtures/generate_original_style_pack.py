"""Reference-layout synthetic fixtures; original records preserved, no official branding."""
from pathlib import Path
from decimal import Decimal as D
from datetime import datetime
import json, calendar, types, zipfile
from reportlab.pdfgen import canvas
from reportlab.lib.pagesizes import A4
from reportlab.lib.colors import HexColor as H
from pypdf import PdfReader
ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'output/pdf/original-style-financial-fixtures-v5';OUT.mkdir(parents=True,exist_ok=True)
reference=ROOT/'output/pdf/grade-complete-specimen-v3/generate.py'
source=reference.read_text()
source=source.replace('folder=ROOT/g;',"folder=ROOT/('Grade_'+g[0]);")
source=source.replace("ROOT/g/'crib_report.pdf'", "ROOT/('Grade_'+g[0])/'crib_report.pdf'")
# Keep the specimen structure without placing an OCR-disrupting stamp over table cells.
source='\n'.join(line for line in source.splitlines() if 'c.translate(298,388)' not in line)
source=source.replace("'STO TEST LENDER A'", "'LOAN REPAY TEST-FAC-'+g+'-1'").replace("'STO TEST LENDER B'", "'LOAN REPAY TEST-FAC-'+g+'-2'")
# Reference-style scoring table; put PD first so flattened headers cannot mislabel the score as PD.
source=source.replace("['Score','Risk Grade','Trend','Probability of Default'],[['N/A' if score is None else score,g,'Stable','N/A' if pd is None else f'{pd:.2f}% (synthetic)']],[118,118,118,195]", "['Probability of Default','Score','Risk Grade','Trend'],[['N/A' if pd is None else f'{pd:.2f}%', 'N/A' if score is None else score,g,'Stable']],[195,118,118,118]")
source=source.replace("fields=[('Institution Category'", "fields=[('Facility ID','facility_id'),('Institution Category'")
source=source.replace("('Repayment Type','repayment_type'),('Entity Code'", "('Repayment Type','repayment_type'),('Entity Code'")
source=source.replace("rows.extend([['Last Update Date'", "rows.extend([['Next Payment Due','29-Oct-2026','29-Oct-2026'],['Last Update Date'")
source=source.replace("rows,[253,148,148],18,7)", "rows,[253,148,148],18,8)")
module=types.ModuleType('specimen_layout');module.__file__=str(reference)
exec(compile(source,str(reference),'exec'),module.__dict__);module.ROOT=OUT

INK=H('#222222');GRAY=H('#e8e8e8');money=lambda value:f'{D(str(value)):,.2f}'

def txt(c,x,y,value,size=9,bold=False):
 c.setFillColor(INK);c.setFont('Helvetica-Bold' if bold else 'Helvetica',size);c.drawString(x,y,str(value))
def box(c,x,y,w,h):c.setStrokeColor(H('#555555'));c.setLineWidth(.5);c.rect(x,y-h,w,h,stroke=1,fill=0)
def payslips(path,data):
 c=canvas.Canvas(str(path),pagesize=A4);income=D(data['verified_input_assumptions']['AverageMonthlyIncomeLkr']);g=data['scenario_id']
 for month in range(4,10):
  box(c,35,804,525,734)
  txt(c,48,786,'SYNTHETIC PAYSLIP - TEST DATA - NOT VALID FOR FINANCIAL USE',8,True)
  c.setFont('Helvetica-Bold',17);c.drawCentredString(297,754,'TEST EXAMPLE SERVICES (PVT) LTD')
  c.setFont('Helvetica',9);c.drawCentredString(297,738,'10 Example Lane, Test City, Sri Lanka | Fictional employer')
  c.setFont('Helvetica-Bold',12);c.drawCentredString(297,708,'EMPLOYEE PAYSLIP - '+calendar.month_name[month].upper()+' 2026')
  box(c,48,688,499,132)
  left=[('Employee No.',f'TEST-EMP-{g}'),('Employee Name',f'TEST NIMAL PERERA {g}'),('Designation','Test Analyst'),('Department','Operations'),('Pay Period',f'01-{month:02d}-2026 to {calendar.monthrange(2026,month)[1]}-{month:02d}-2026')]
  right=[('NIC / ID',data['identity']),('Payroll Ref.',f'PAY-{g}-2026{month:02d}'),('Payment Date',f'28-{calendar.month_abbr[month]}-2026'),('Payment Method','Bank credit'),('Bank Account',f'TEST-ACCT-{g}')]
  for i,((a,b),(a2,b2)) in enumerate(zip(left,right)):
   y=670-i*22;txt(c,56,y,a,8,True);txt(c,144,y,b,8);txt(c,311,y,a2,8,True);txt(c,397,y,b2,8)
  # Conventional two-sided payroll table, no tutorial content in the earnings rows.
  x=[48,220,297,469,547];top=532;bottom=340
  c.setFillColor(GRAY);c.rect(48,top-27,499,27,fill=1,stroke=0);box(c,48,top,499,top-bottom)
  for xx in x[1:-1]:c.line(xx,top,xx,bottom)
  for xx,word in [(56,'EARNINGS'),(228,'LKR'),(305,'DEDUCTIONS'),(477,'LKR')]:txt(c,xx,514,word,9,True)
  earnings=[('Basic salary',income+10000),('Fixed allowance',D(10000)),('Overtime',D(0)),('Other earnings',D(0))]
  deductions=[('Employee contribution',D(8000)),('Tax withholding',D(12000)),('Other deductions',D(0)),('Salary advance recovery',D(0))]
  for i,((label,amount),(deduct,damt)) in enumerate(zip(earnings,deductions)):
   y=484-i*31;txt(c,56,y,label,8.5);txt(c,305,y,deduct,8.5)
   c.setFont('Helvetica',8.5);c.drawRightString(289,y,money(amount));c.drawRightString(539,y,money(damt))
  c.line(48,369,547,369);txt(c,56,350,'GROSS PAY',9,True);txt(c,305,350,'TOTAL DEDUCTIONS',8.5,True)
  c.setFont('Helvetica-Bold',9);c.drawRightString(289,350,money(income+20000));c.drawRightString(539,350,money(20000))
  box(c,48,319,499,50);txt(c,62,290,'NET PAY TRANSFERRED TO BANK (LKR)',10,True)
  c.setFont('Helvetica-Bold',15);c.drawRightString(531,287,money(income))
  # Payroll reference statistic, printed once so the current extractor can read the six-month net average.
  if month==4:
   txt(c,56,245,'Average Monthly Income: '+money(income),8)
   txt(c,56,231,'Net-pay average for Apr-Sep 2026; see linked bank salary credits.',7.5)
  txt(c,56,197,'Prepared by: TEST PAYROLL',8);txt(c,322,197,'Employee acknowledgement: __________________',8)
  txt(c,56,176,'No real signature, stamp or employer certification is represented.',7.5)
  txt(c,56,139,'TEST NOTE: Deduction amounts are illustrative, not statutory calculations.',7.5)
  txt(c,56,125,'Loan installments shown in the CRIB report are bank debits, not payroll deductions.',7.5)
  txt(c,56,91,'Pay date and net amount match the SALARY credit in the corresponding bank statement.',7)
  txt(c,475,49,f'Slip {month-3} of 6',7);c.showPage()
 c.save()

manifest=[]
for letter in 'ABCDE':
 data=json.loads((ROOT/f'output/pdf/A-E-financial-scenarios/Grade_{letter}/expected.json').read_text());g=data['scenario_id'];a=data['verified_input_assumptions']
 months,average=module.bank(g,D(a['AverageMonthlyIncomeLkr']),D(a['MonthlyDebtObligationsLkr']),D(data['bank_statement_months'][0]['opening_lkr']))
 assert average==D(a['AverageAccountBalanceLkr'])
 closed=module.crib(g,data['bureau_score'],data['bureau_probability_of_default_percent'],data['credit_facilities'],max(f['ndia'] for f in data['credit_facilities']))
 folder=OUT/f'Grade_{letter}'
 (folder/'bank_statement.pdf').replace(folder/f'Grade_{letter}_Bank_Statement.pdf')
 (folder/'crib_report.pdf').replace(folder/f'Grade_{letter}_CRIB_Report.pdf')
 payslips(folder/f'Grade_{letter}_Salary_Slips.pdf',data)
 for suffix,count in [('Bank_Statement',6),('CRIB_Report',10),('Salary_Slips',6)]:
  pdf=PdfReader(folder/f'Grade_{letter}_{suffix}.pdf');assert len(pdf.pages)==count
  assert all('SYNTHETIC' in page.extract_text() for page in pdf.pages)
 for original,new in zip(data['bank_statement_months'],months):
  assert original['daily_closing_balances_lkr']==new['daily_closing_balances_lkr']
  for tx,f in zip([tx for tx in new['transactions'] if tx['classification']=='debt_payment'],data['credit_facilities']):
   assert f['facility_id'] in tx['particulars'] and D(tx['debit_lkr'])==D(f['installment'])
 (folder/'expected.json').write_text(json.dumps(data,indent=2))
 (folder/'reviewer-inputs.json').write_text(json.dumps({'consistency':a['IncomeConsistencyRatio'],'defaultHistory':a['HasDefaultHistory'],'requestedLeasePayment':a['RequestedMonthlyLeasePaymentLkr'],'note':'Explicit synthetic reviewer inputs, not claimed standard bank/CRIB fields.'},indent=2))
 manifest.append({'scenario':letter,'income':a['AverageMonthlyIncomeLkr'],'monthly_debt':a['MonthlyDebtObligationsLkr'],'grade':data['expected_result']['lease_grade'],'score':data['expected_result']['total_score']})

c=canvas.Canvas(str(OUT/'START_HERE.pdf'),pagesize=A4)
txt(c,35,805,'ORIGINAL-STYLE FINANCIAL TEST PACK v5',17,True)
lines=['SYNTHETIC TEST DOCUMENTS - FICTIONAL DATA ONLY','Bank: statement-of-account header, postal address block, account details,','dense transaction rows, debit/credit columns, running balances and monthly totals.','CRIB: ten-page specimen order with dashboard, scoring, facilities and payment history.','Payslip: conventional payroll form with employer/employee details, earnings,','deductions, gross pay, net pay, bank account and payroll reference.','','Use all three PDFs from the SAME Grade folder. Never mix scenario applicants.','The original A-E financial records, monthly debts and expected grades are preserved.','Facility IDs in bank loan debits match the CRIB facility matrix.','Each salary slip matches the corresponding bank credit by month and net amount.','','The actual CRIB logo, real personal data, signatures and certification are not copied.','Test labels stay outside the table cells to keep installments and LKR readable.','No original payslip reference was supplied; the payroll form is a conventional layout.','','Reviewer-only consistency/default-history inputs are in reviewer-inputs.json.','Enter the proposed lease payment separately. Original-style reports do not claim','that a standard bank or CRIB report officially calculates those research inputs.','','Scenario     Net monthly income      Monthly debt       Expected project result']
for i,line in enumerate(lines):txt(c,35,770-i*18,line,9, i==0)
y=770-len(lines)*18-10
for row in manifest:
 txt(c,35,y,f"{row['scenario']}                  {money(row['income'])}                   {money(row['monthly_debt'])}                {row['grade']} / {row['score']}",9);y-=23
c.showPage();c.save()
(OUT/'manifest.json').write_text(json.dumps(manifest,indent=2))
(OUT/'README.md').write_text('Original-style synthetic fixtures v5. Bank and CRIB layouts reuse the reference-based specimen structure, with no disruptive diagonal text over cells. Payslips use a conventional payroll form because no original payslip reference was supplied. No real branding, personal identities, official signatures or certification. See START_HERE.pdf, reviewer-inputs.json and expected.json.\n')
print('Generated 16 original-style PDFs, 111 pages:',OUT)
