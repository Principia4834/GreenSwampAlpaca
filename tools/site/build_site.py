"""Build the GitHub Pages site (landing page, Quick Start, User Guide and PDFs).

Usage: python tools/site/build_site.py [output-dir]   (default: _site)

Needs pandoc on PATH. PDFs need Chrome, Chromium or Edge (set BROWSER to override).
"""
import os, re, shutil, subprocess, sys, glob
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DOCS = ROOT / 'GreenSwamp.Alpaca.Server' / 'docs'
HERE = Path(__file__).parent
OUT = Path(sys.argv[1] if len(sys.argv) > 1 else ROOT / '_site').resolve()
REPO = 'https://github.com/Principia4834/GreenSwampAlpaca'


def read(p):
    return Path(p).read_text(encoding='utf-8-sig').replace('\r\n', '\n')


def fix_links(t):
    t = t.replace('](GreenSwamp.Alpaca.Server/docs/QUICK-START.md', '](quick-start.html')
    t = t.replace('](GreenSwamp.Alpaca.Server/docs/USER-GUIDE.md', '](user-guide.html')
    t = t.replace('](QUICK-START.md', '](quick-start.html')
    t = t.replace('](USER-GUIDE.md', '](user-guide.html')
    t = t.replace('](LICENSE.txt)', '](%s/blob/master/LICENSE.txt)' % REPO)
    t = t.replace('GreenSwamp.Alpaca.Server/docs/images/user-guide/', 'images/user-guide/')
    return t


def pandoc(md, out, title, cls, home=False, doc=False):
    src = HERE / ('_tmp_%s.md' % out.stem)
    src.write_text(md, encoding='utf-8')
    cmd = ['pandoc', str(src), '-f', 'gfm+attributes', '-t', 'html5', '--wrap=none',
           '--template', str(HERE / 'template.html'), '-o', str(out),
           '-V', 'pagetitle=' + title, '-V', 'pageclass=' + cls]
    if home:
        cmd += ['-V', 'home=1']
    if doc:
        cmd += ['-V', 'doc=1']
    try:
        subprocess.run(cmd, check=True)
    finally:
        src.unlink(missing_ok=True)


def find_browser():
    cands = [os.environ.get('BROWSER', '')]
    for n in ('google-chrome', 'google-chrome-stable', 'chromium', 'chromium-browser', 'chrome', 'msedge'):
        cands.append(shutil.which(n) or '')
    cands += [r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',
              r'C:\Program Files\Microsoft\Edge\Application\msedge.exe',
              r'C:\Program Files\Google\Chrome\Application\chrome.exe',
              '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome']
    return next((c for c in cands if c and os.path.exists(c)), None)


def make_pdf(browser, html, pdf):
    profile = OUT / ('_profile_' + html.stem)
    cmd = [browser, '--headless=new', '--no-sandbox', '--disable-gpu', '--no-pdf-header-footer',
           '--user-data-dir=' + str(profile), '--virtual-time-budget=20000',
           '--print-to-pdf=' + str(pdf), html.resolve().as_uri()]
    subprocess.run(cmd, check=True, timeout=300)
    shutil.rmtree(profile, ignore_errors=True)
    if not pdf.exists() or pdf.stat().st_size < 10000:
        raise SystemExit('PDF not produced: %s' % pdf)


if OUT.exists():
    shutil.rmtree(OUT)
OUT.mkdir(parents=True)
shutil.copyfile(HERE / 'style.css', OUT / 'style.css')
shutil.copytree(DOCS / 'images' / 'user-guide', OUT / 'images' / 'user-guide')
(OUT / '.nojekyll').write_text('')

# Landing page: everything after the first horizontal rule of the README (the hero is in the template).
readme = read(ROOT / 'README.md')
body = readme.split('\n---\n', 1)[1]
pandoc(fix_links(body), OUT / 'index.html', 'Green Swamp Alpaca Server', 'home', home=True)

qs = read(DOCS / 'QUICK-START.md')
pandoc(fix_links(qs), OUT / 'quick-start.html', 'Quick Start - Green Swamp Alpaca Server', 'doc quick', doc=True)
ug = read(DOCS / 'USER-GUIDE.md')
pandoc(fix_links(ug), OUT / 'user-guide.html', 'User Guide - Green Swamp Alpaca Server', 'doc guide', doc=True)

browser = find_browser()
if not browser:
    raise SystemExit('No Chrome/Chromium/Edge found for PDF generation (set BROWSER)')
make_pdf(browser, OUT / 'quick-start.html', OUT / 'Quick-Start.pdf')
make_pdf(browser, OUT / 'user-guide.html', OUT / 'User-Guide.pdf')

# ---- link check on the generated pages ----
problems = 0
ids = {}
for f in OUT.glob('*.html'):
    ids[f.name] = set(re.findall(r'\bid="([^"]+)"', f.read_text(encoding='utf-8')))
for f in OUT.glob('*.html'):
    h = f.read_text(encoding='utf-8')
    for m in re.finditer(r'(?:href|src)="([^"]+)"', h):
        u = m.group(1)
        if u.startswith(('http://', 'https://', 'mailto:', 'data:')):
            continue
        path, _, frag = u.partition('#')
        target = f.name if not path else path
        if not (OUT / target).exists():
            print('BROKEN file', f.name, u); problems += 1
        elif frag and target.endswith('.html') and frag not in ids.get(target, set()):
            print('BROKEN anchor', f.name, u); problems += 1
print('pages built in', OUT, '- broken links:', problems)
for p in sorted(OUT.glob('*.pdf')):
    print(p.name, p.stat().st_size // 1024, 'KB')
