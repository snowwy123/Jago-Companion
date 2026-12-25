# Pulls and drags real notes over a bright sheet and photographs the screen. Needs a visible desktop; takes about half a minute.
from pathlib import Path
import os,subprocess,json,time
repo=Path(__file__).resolve().parents[2];work=Path(os.environ.get('JAGO_COMPANION_TEST_WORK',str(repo/'Source/Tests/Run')))/('resize-'+time.strftime('%Y%m%d-%H%M%S'));work.mkdir(parents=True)
subprocess.run([str(repo/'Jago-Companion.exe'),'--test',str(work)],env={**os.environ,'JAGO_SUITE_ROOT':str(work/'Suite'),'JAGO_COMPANION_RESIZE':'1'},timeout=90)
if not (work/'resize-result.json').exists():
    error=json.loads((work/'result.json').read_text()).get('error','') if (work/'result.json').exists() else 'Companion gave no result'
    print(error.splitlines()[0]);raise SystemExit(2 if 'SKIPPED' in error else 1)
bad=[]
for r in json.loads((work/'resize-result.json').read_text()):
    print(r)
    # A screen frame can fall between two window updates, so a stray one is allowed; a pattern is not.
    if r['frames']<30 or r['holes'] or r['edges']>2 or r['blinks']+r['drifts']>r['frames']*.1: bad.append(r['name'])
assert not bad,bad
print('Notes stay whole while resizing and dragging')
