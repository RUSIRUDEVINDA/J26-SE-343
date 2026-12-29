from pathlib import Path
import json,hashlib,zipfile
from pypdf import PdfReader
ROOT=Path(__file__).resolve().parents[2];PACK=ROOT/'output/pdf/linked-financial-fixtures-v4'
verification=json.loads((PACK/'verification.json').read_text())
verification['visual_review']={'pdf_files':16,'pages':sum(len(PdfReader(p).pages) for p in PACK.rglob('*.pdf')),'status':'All pages rendered and contact sheets inspected; representative pages inspected at larger size.'}
assert verification['visual_review']['pages']==76
assert verification['results'][-1]['live_azure_ocr']=='passed'
(PACK/'verification.json').write_text(json.dumps(verification,indent=2))
hashes={str(p.relative_to(PACK)):hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(PACK.rglob('*')) if p.is_file() and p.name!='SHA256SUMS.json'}
(PACK/'SHA256SUMS.json').write_text(json.dumps(hashes,indent=2))
for g in 'ABCDE':
 path=PACK.parent/f'linked-financial-v4-Grade_{g}.zip'
 with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED) as archive:
  for file in sorted((PACK/f'Grade_{g}').iterdir()):archive.write(file,file.relative_to(PACK))
 with zipfile.ZipFile(path) as archive:assert archive.testzip() is None
path=PACK.parent/'linked-financial-fixtures-v4.zip'
with zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED) as archive:
 for file in sorted(PACK.rglob('*')):
  if file.is_file():archive.write(file,file.relative_to(PACK.parent))
with zipfile.ZipFile(path) as archive:
 assert archive.testzip() is None
 assert len([name for name in archive.namelist() if name.endswith('.pdf')])==16
print('Ready:',path,'Bytes:',path.stat().st_size)
