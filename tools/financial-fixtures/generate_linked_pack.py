"""Rebuild linked synthetic PDFs from the existing A-E ground-truth records."""
from pathlib import Path
from decimal import Decimal as D
from datetime import datetime
import json, zipfile, hashlib, calendar
from reportlab.platypus import SimpleDocTemplate, Paragraph, Table, TableStyle, Spacer, PageBreak
from reportlab.lib import colors
from reportlab.lib.styles import getSampleStyleSheet, ParagraphStyle
from reportlab.lib.pagesizes import A4
from pypdf import PdfReader

ROOT=Path(__file__).resolve().parents[2]
SOURCE=ROOT/'output/pdf/A-E-financial-scenarios'
OUT=ROOT/'output/pdf/linked-financial-fixtures-v4'
OUT.mkdir(parents=True,exist_ok=True)
styles=getSampleStyleSheet()
styles.add(ParagraphStyle(name='BodySmall',fontName='Helvetica',fontSize=9,leading=13,spaceAfter=7))
styles.add(ParagraphStyle(name='CellSmall',fontName='Helvetica',fontSize=8,leading=10))
styles['Title'].fontSize=22
styles['Title'].leading=26
TEAL=colors.HexColor('#17484A'); LINE=colors.HexColor('#D5E0E1')
P=lambda text: Paragraph(str(text),styles['BodySmall'])
money=lambda n:f'{D(str(n)):,.2f}'

def table(rows,widths,size=9):
    t=Table([[Paragraph(('<font color="#FFFFFF">'+str(v)+'</font>') if row is rows[0] else str(v),ParagraphStyle(name='tmp',fontName='Helvetica',fontSize=size,leading=size+3)) for v in row] for row in rows],colWidths=widths,repeatRows=1,hAlign='LEFT')
    t.setStyle(TableStyle([('BACKGROUND',(0,0),(-1,0),TEAL),('TEXTCOLOR',(0,0),(-1,0),colors.white),('GRID',(0,0),(-1,-1),.45,LINE),('VALIGN',(0,0),(-1,-1),'TOP'),('LEFTPADDING',(0,0),(-1,-1),7),('RIGHTPADDING',(0,0),(-1,-1),7),('TOPPADDING',(0,0),(-1,-1),2 if size<8 else 5),('BOTTOMPADDING',(0,0),(-1,-1),2 if size<8 else 5),('ROWBACKGROUNDS',(0,1),(-1,-1),[colors.white,colors.HexColor('#F4F8F8')])]))
    # Paragraph text colour is independent of TableStyle.
    for cell in t._cellvalues[0]: cell.style.textColor=colors.white
    return t

def footer(c,doc):
    c.setFillColor(TEAL); c.setFont('Helvetica-Bold',8)
    c.drawString(42,814,'SYNTHETIC TEST DOCUMENT - FICTIONAL DATA - NOT VALID FOR FINANCIAL USE')
    c.setStrokeColor(LINE);c.line(42,805,553,805);c.line(42,42,553,42)
    c.setFont('Helvetica',7);c.drawString(42,29,'Software testing only | No bank, employer or credit-bureau certification')
    c.drawRightString(553,29,f'Page {doc.page}')

def build(path,story,pages):
    SimpleDocTemplate(str(path),pagesize=A4,leftMargin=42,rightMargin=42,topMargin=53,bottomMargin=55).build(story,onFirstPage=footer,onLaterPages=footer)
    assert len(PdfReader(path).pages)==pages,(path,len(PdfReader(path).pages))

def heading(title,d):
    return [Paragraph(title,styles['Title']),P(f"Applicant: TEST NIMAL PERERA {d['scenario_id']} | Identity: {d['identity']} | Bank account: TEST-ACCT-{d['scenario_id']}"),P('Employer: TEST EXAMPLE SERVICES | Currency: LKR | Evidence: 01-Apr-2026 to 30-Sep-2026')]

manifest=[]
for grade in 'ABCDE':
    d=json.loads((SOURCE/f'Grade_{grade}/expected.json').read_text())
    folder=OUT/f'Grade_{grade}';folder.mkdir(exist_ok=True)
    facilities=d['credit_facilities']; inputs=d['verified_input_assumptions']
    income=D(inputs['AverageMonthlyIncomeLkr']); debt=sum(D(f['installment']) for f in facilities)
    assert debt==D(inputs['MonthlyDebtObligationsLkr'])
    bank_tables=[]; bank_story=[]; salary_story=[]; links=[]
    for index,month in enumerate(d['bank_statement_months']):
        if index: bank_story.append(PageBreak());salary_story.append(PageBreak())
        monthlabel=datetime.strptime(month['month'],'%Y-%m').strftime('%B %Y')
        bank_story+=heading('Bank statement',d)+[Paragraph(monthlabel,styles['Heading2'])]
        if index==0: bank_story += [P('Reviewed income consistency ratio: 1.00. This is an explicit synthetic reviewer assumption for six equal salary credits, not an official bank measure.')]
        rows=[['DATE','PARTICULARS','DEBITS','CREDITS','BALANCE']]
        date=lambda iso:datetime.fromisoformat(iso).strftime('%d%b%Y').upper()
        rows.append([date(month['month']+'-01'),'B/F','','',money(month['opening_lkr'])+'Cr'])
        balance=D(month['opening_lkr']);loanindex=0;salary_credit=D(0)
        for tx in month['transactions']:
            description=tx['particulars']
            if tx['classification']=='debt_payment':
                f=facilities[loanindex];loanindex+=1
                assert D(tx['debit_lkr'])==D(f['installment'])
                description=f"LOAN REPAY {f['facility_id']}"
                links.append({'month':month['month'],'facility_id':f['facility_id'],'bank_payment':tx['debit_lkr'],'crib_installment':f['installment']})
            if tx['classification']=='qualifying_income':
                salary_credit+=D(tx['credit_lkr']);description=f"SALARY PAY-{d['scenario_id']}-{month['month'].replace('-','')}"
            balance+=D(tx['credit_lkr'])-D(tx['debit_lkr']);assert balance==D(tx['balance_lkr'])
            rows.append([date(tx['date']),description,money(tx['debit_lkr']) if D(tx['debit_lkr']) else '',money(tx['credit_lkr']) if D(tx['credit_lkr']) else '',money(balance)+'Cr'])
        assert loanindex==len(facilities) and salary_credit==income and balance==D(month['closing_lkr'])
        year,mon=map(int,month['month'].split('-'));last=f'{year:04d}-{mon:02d}-{calendar.monthrange(year,mon)[1]:02d}'
        rows.append([date(last),'C/F','','',money(balance)+'Cr'])
        rows.append(['','TOTAL',money(month['total_debits_lkr']),money(month['total_credits_lkr']),''])
        bank_tables.append(rows)
        bank_story += [table(rows,[59,220,77,77,78],size=7.5),Spacer(1,8),P(f"Regular loan repayments this month: LKR {money(debt)}. Match the LOAN REPAY references to the CRIB facility IDs. Rent and own-account transfers are not loan installments.")]
        salary_story+=heading('Salary slip',d)+[Paragraph(monthlabel,styles['Heading2']),P(f"Payroll reference: PAY-{d['scenario_id']}-{month['month'].replace('-','')} | Payment date: 28-{datetime.strptime(month['month'],'%Y-%m').strftime('%b-%Y')} | Employment: Full-Time | Tenure: 36 months")]
        if index==0: salary_story += [P(f"Average Monthly Income: {money(income)}. Six-month average net salary paid to the bank account; excludes gross-pay deductions.")]
        salary_story += [table([['EARNINGS','LKR'],['Basic salary',money(income+20000)],['Gross earnings',money(income+20000)]],[355,156],10),Spacer(1,16),table([['DEDUCTIONS','LKR'],['Illustrative employee contribution',money(8000)],['Illustrative tax withholding',money(12000)],['Total deductions',money(20000)]],[355,156],10),Spacer(1,16),table([['PAYMENT','LKR'],['Net salary paid to bank',money(income)]],[355,156],12),Spacer(1,12),P('Gross earnings minus total deductions equals net salary. Deduction amounts are invented test values, not statutory tax or contribution calculations. Loan installments are paid separately from the bank account and are not deducted again here.'),P('Match this net salary and payroll reference to the SALARY credit in the bank statement. No real employee signature or employer certification is represented.')]
    build(folder/f'Grade_{grade}_Bank_Statement.pdf',bank_story,6)
    build(folder/f'Grade_{grade}_Salary_Slips.pdf',salary_story,6)
    crib=heading('CRIB-style credit report',d)
    crib += [P('Report date: 30-Sep-2026. Fictional bureau-style format for extraction testing; not an official CRIB report.'),table([['Probability of Default','Score','Risk Grade','Trend'],[str(d['bureau_probability_of_default_percent'])+'%',str(d['bureau_score']),d['bureau_subgrade'],'Synthetic assigned']],[151,70,90,200],10),Spacer(1,12),P(f"Credit Risk Grade: {d['bureau_subgrade']}. This bureau subgrade is distinct from the project's financial-feasibility grade."),Paragraph('Existing debts to pay',styles['Heading2']),table([['Facility ID','Monthly installment (LKR)','Outstanding principal (LKR)']]+[[f['facility_id'],money(f['installment']),money(f['current_balance'])] for f in facilities],[205,150,156],10),P(f"Scheduled monthly installments total (LKR): {money(debt)}. This is the regular monthly commitment, not the outstanding principal."),P(f"Current arrears total (LKR): {money(sum(D(f['arrears']) for f in facilities))}. Arrears are a separate overdue amount, not automatically an extra recurring installment."),P(f"Next scheduled payment: 29-Oct-2026. Regular amount due: LKR {money(debt)}; overdue arrears require a separate settlement arrangement."),P(f"Reviewed Default History Indicator: {str(inputs['HasDefaultHistory'])}. Explicit synthetic reviewer assumption supported by the source scenario; not inferred from the grade."),P('All scores, probabilities, statuses and history flags are assigned fictional test evidence. No bureau model accuracy or government approval is claimed.'),PageBreak()]
    crib+=heading('Active credit facility details',d)
    labels=[('Credit Facility Index','index'),('Facility ID','facility_id'),('Institution Category','institution_category'),('Member','member'),('Branch','branch'),('Credit Facility Type','type'),('Credit Facility Status','status'),('Ownership Indicator','ownership'),('Currency','currency'),('Amount Granted/Limit','amount_granted'),('Current Balance','current_balance'),('Amount in Arrears','arrears'),('Installment Amount','installment'),('Repayment Type','repayment_type'),('Days in Arrears','ndia')]
    moneykeys={'amount_granted','current_balance','arrears','installment'}
    facilityrows=[[label]+[money(f[key]) if key in moneykeys else str(f[key]) for f in facilities] for label,key in labels]
    crib += [table(facilityrows,[215,148,148],10),Spacer(1,12),P('ACTV = active; OWN = individual borrower; JNT = joint borrower; GRT = guarantor; MNLY = monthly; LKR = Sri Lankan rupees. Only active borrower facilities with an explicit currency, installment and frequency enter the monthly repayment total.'),P('Clear table cells and header/footer-only test labels keep currency and installment values readable by OCR. Outstanding balances must never be converted into monthly payments.'),PageBreak()]
    crib+=heading('Repayment reconciliation',d)
    crib += [table([['Statement month',facilities[0]['facility_id'],facilities[1]['facility_id'],'Total paid (LKR)']]+[[m['month'],money(facilities[0]['installment']),money(facilities[1]['installment']),money(debt)] for m in d['bank_statement_months']],[95,139,139,138],9),Spacer(1,12),P('Each payment above appears as a separate bank debit. These six current payments do not automatically settle historic arrears. Reported current balances and arrears are retained from the original scenario records; no unsupported amortization or interest-rate assumption is introduced.'),Paragraph('Closed facilities and reviewed history',styles['Heading2']),table([['Status','Current balance (LKR)','Written off (LKR)']]+[[f['status'],money(f['current']),money(f['writeoff'])] for f in d['closed_facilities']],[231,140,140],10),P(d['scenario_description']['crib'])]
    build(folder/f'Grade_{grade}_CRIB_Report.pdf',crib,3)
    crib_tables=[[['Probability of Default','Score','Risk Grade','Trend'],[str(d['bureau_probability_of_default_percent'])+'%',str(d['bureau_score']),d['bureau_subgrade'],'Synthetic assigned']],facilityrows]
    expected={'scenario_id':d['scenario_id'],'synthetic':True,'source_records_preserved':True,'expected_fields':{'income':str(income),'balance':inputs['AverageAccountBalanceLkr'],'debt':str(debt),'consistency':inputs['IncomeConsistencyRatio'],'overdrafts':str(inputs['OverdraftCountInEvidenceWindow']),'grade':d['bureau_subgrade'],'defaultHistory':str(inputs['HasDefaultHistory']).lower()},'requested_lease_payment_lkr':inputs['RequestedMonthlyLeasePaymentLkr'],'expected_assessment':d['expected_result'],'payment_links':links,'credit_facilities':facilities,'salary_net_each_month_lkr':str(income),'source_expected_json':str((SOURCE/f'Grade_{grade}/expected.json').relative_to(ROOT))}
    (folder/'expected.json').write_text(json.dumps(expected,indent=2))
    # Exact source tables support offline parser tests, separate from real Azure evidence.
    for kind,tables,pages in [('bank',bank_tables,6),('crib',crib_tables,3)]:
        raw='\n'.join(PdfReader(folder/f'Grade_{grade}_{"Bank_Statement" if kind=="bank" else "CRIB_Report"}.pdf').pages[i].extract_text() for i in range(pages))
        payload={'kind':kind,'fileName':f'Grade_{grade}_{kind}.pdf','text':raw,'pagesRead':pages,'totalPages':pages,'isComplete':True,'pageNumbers':list(range(1,pages+1)),'tables':tables,'fields':{},'reviewReasons':[]}
        (folder/f'{kind}_mapping_input.json').write_text(json.dumps(payload,indent=2))
    manifest.append(expected)

summary=[Paragraph('Linked financial test pack v4',styles['Title']),P('Five A-E scenarios. Each contains a six-month bank statement, a three-page CRIB-style report, six salary slips, exact payment links and expected system results. All records are fictional.'),table([['Scenario','Net monthly salary','Existing monthly debt','Proposed lease','Expected grade']]+[[d['scenario_id'],money(d['expected_fields']['income']),money(d['expected_fields']['debt']),money(d['requested_lease_payment_lkr']),d['expected_assessment']['lease_grade']] for d in manifest],[75,117,117,105,97],9),Paragraph('How to test',styles['Heading2']),P('1. Choose all three PDFs from the same Grade folder. Do not mix applicants or versions. 2. Validate and process the files. 3. Review income, balance, active facility installments and original CRIB subgrade. 4. Verify the explicit synthetic consistency and default-history assumptions. 5. Enter the proposed lease payment from expected.json, then confirm and assess.'),P('The bank statement repeats facility IDs on each monthly loan payment. Salary net pay matches the bank credit for the same month. The CRIB facility table lists ACTV / OWN / LKR / MNLY plus an explicit installment for both debts. Current principal, monthly installments and overdue arrears are intentionally separate.'),P('Expected grades belong to the project research scoring contract, not CRIB or a government approval decision. Offline mapping inputs are ground-truth fixtures, not proof that Azure OCR has read every cell correctly. See verification.json for the checks actually performed.')]
build(OUT/'START_HERE.pdf',summary,1)
(OUT/'manifest.json').write_text(json.dumps(manifest,indent=2))
(OUT/'README.md').write_text('Synthetic test pack v4. Original scenario records and expected A-E grades are retained. Each folder has bank, CRIB and salary PDFs, exact source tables, and expected.json. Test all three PDFs from one folder together. See START_HERE.pdf. No official logos, signatures, or certification. All deductions are illustrative.\n')
print('Generated 16 PDFs:',OUT)
