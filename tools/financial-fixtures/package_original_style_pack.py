from pathlib import Path
import json,zipfile,hashlib
from pypdf import PdfReader
ROOT=Path(__file__).resolve().parents[2];PACK=ROOT/'output/pdf/original-style-financial-fixtures-v5'
pdfs=sorted(PACK.rglob('*.pdf'));assert len(pdfs)==16
assert sum(len(PdfReader(p).pages) for p in pdfs)==111
report=json.loads((PACK/'verification.json').read_text())
checks=report['live_azure_ocr_grade_E']
assert len(checks)==3 and all(r.get('complete') and all(f['passed'] for f in r['fields'].values()) for r in checks),checks
report['live_check_result']='Grade E bank, 10-page CRIB and six payslips passed page coverage and expected field checks.'
report['visual_review']='All 111 pages rendered and visually inspected, including larger bank, dashboard, facility and payroll views.'
report['reference_fidelity']={'bank':'Previous reference-style statement layout, with postal address, account header and transaction stripes.','crib':'Original ten-page specimen section structure and table orientation; fictional branding and identities.','payslip':'Conventional payroll form; no original payslip reference supplied.'}
(PACK/'verification.json').write_text(json.dumps(report,indent=2))
(PACK/'SHA256SUMS.json').write_text(json.dumps({str(p.relative_to(PACK)):hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(PACK.rglob('*')) if p.is_file() and p.name!='SHA256SUMS.json'},indent=2))
archive=PACK.parent/'original-style-financial-fixtures-v5.zip'
with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED) as z:
 for p in sorted(PACK.rglob('*')):
  if p.is_file():z.write(p,p.relative_to(PACK.parent))
with zipfile.ZipFile(archive) as z:assert z.testzip() is None
print(archive,archive.stat().st_size,'bytes')
