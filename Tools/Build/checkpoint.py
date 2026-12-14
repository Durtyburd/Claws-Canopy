#!/usr/bin/env python3
"""Queue Unity recovery checkpoint profiles and require fresh results."""
import argparse, csv, io, json, os, shutil, subprocess, sys, time
from datetime import datetime, timezone
from pathlib import Path

ROOT=Path(__file__).resolve().parents[2]
VALID=ROOT/'prototype-validation'; LOCK=VALID/'checkpoint.lock'; STATUS=VALID/'checkpoint-status.json'
REQUEST=ROOT/'.prototype-request'; RESULT=ROOT/'prototype-result.txt'
PROFILES={
 'scale':['refresh','creature-scales','player-visuals','dinosaur-visuals','forest-hunts','scale-previews','supplied-visuals-check','forest-smoke','loaded-smoke','forest-build','model-check'],
 'models':['refresh','player-visuals','dinosaur-visuals','supplied-visuals-check','forest-smoke','loaded-smoke','forest-build','model-check'],
 'quickrefresh':['refresh'], 'validate':['refresh','validate','forest-audit'], 'forest-audit':['refresh','forest-audit'],
 'package':['forest-build','model-check'], 'model-check':['model-check'],
 'supplied-assets':['refresh','player-visuals','supplied-creatures','forest-hunts','remove-camp','forest-border','supplied-roster-check','forest-smoke','loaded-smoke','forest-build','assets-check'],
 'assets-package':['forest-build','assets-check'], 'assets-check':['assets-check']}
# Resume only after the full profile already generated and registered the species prefabs.
PROFILES['supplied-assets-verify']=PROFILES['supplied-assets'][4:]
PROFILES['visual-refresh']=['supplied-creatures','forest-hunts','remove-camp','forest-border','supplied-roster-check','forest-smoke','forest-audit','forest-build','assets-check']
PROFILES['border-polish']=['forest-border','forest-audit','forest-build','assets-check']
PROFILES['environment']=['supplied-vegetation','forest-smoke','forest-audit','forest-build','environment-check']
# Recheck gameplay changes against the already authored level without rebaking placement.
PROFILES['wildlife']=['wildlife-build','wildlife-check']
PROFILES['crew-preview']=['crew-build']
# Build only when the wildlife port is occupied by a long-running observation.
PROFILES['wildlife-preview']=['wildlife-build']
PROFILES['wildlife-test']=['wildlife-check']
PROFILES['orbital-route']=['loaded-smoke','forest-build','environment-check']
PROFILES['orbital']=['forest-smoke','loaded-smoke','forest-build','environment-check']
PROFILES['forest-recovery']=PROFILES['environment'][1:]
PROFILES['environment-package']=['forest-build','environment-check']
PROFILES['environment-check']=['environment-check']
PROFILES['bridges']=['refresh','timber-bridges']
PLAY={'smoke','forest-smoke','loaded-smoke'}
def now(): return datetime.now(timezone.utc).isoformat(timespec='milliseconds').replace('+00:00','Z')
def status(profile,state,step,start,steps,message=''):
 VALID.mkdir(parents=True,exist_ok=True); tmp=STATUS.with_suffix('.tmp')
 tmp.write_text(json.dumps({'profile':profile,'state':state,'step':step,'started_utc':start,'updated_utc':now(),'message':message,'steps':steps},indent=2)+'\n',encoding='utf-8'); os.replace(tmp,STATUS)
 summary=VALID/'checkpoint-status.txt'; summary_tmp=summary.with_suffix('.tmp')
 summary_tmp.write_text(f'{profile}: {state} | {step or "complete"}\nUpdated UTC: {now()}\n{message}\n',encoding='utf-8'); os.replace(summary_tmp,summary)
def alive(pid):
 if pid<=0:raise RuntimeError('Invalid checkpoint owner PID')
 if os.name=='nt':
  # Query Windows process inventory read-only rather than using Unix signal-zero semantics.
  tool=Path(os.environ.get('SystemRoot','C:/Windows'))/'System32'/'tasklist.exe'
  inventory=subprocess.run([str(tool),'/FI',f'PID eq {pid}','/FO','CSV','/NH'],capture_output=True,text=True,check=False)
  if inventory.returncode:raise RuntimeError('Cannot verify checkpoint owner; retaining lock')
  return any(len(row)>1 and row[1]==str(pid) for row in csv.reader(io.StringIO(inventory.stdout)))
 try: os.kill(pid,0); return True
 except PermissionError: return True
 except ProcessLookupError: return False
 except OSError as e: return getattr(e,'winerror',None)==5
def lock():
 VALID.mkdir(parents=True,exist_ok=True)
 for n in range(2):
  try:
   fd=os.open(LOCK,os.O_CREAT|os.O_EXCL|os.O_WRONLY,0o600)
   with os.fdopen(fd,'w') as f: json.dump({'pid':os.getpid(),'started_utc':now()},f)
   return
  except FileExistsError:
   try: rec=json.loads(LOCK.read_text()); pid=int(rec['pid'])
   except Exception as e: raise RuntimeError('Checkpoint lock is malformed; inspect manually: '+str(LOCK)) from e
   if alive(pid): raise RuntimeError(f'Checkpoint already active (PID {pid})')
   if n: raise RuntimeError('Could not claim checkpoint lock after stale-lock removal')
   LOCK.unlink()
def unlock():
 try:
  if int(json.loads(LOCK.read_text()).get('pid',-1))==os.getpid(): LOCK.unlink()
 except Exception: pass
def fresh(path,stamp):
 try:
  if path.stat().st_mtime_ns<stamp:return None
  return path.read_text(encoding='utf-8',errors='replace').strip()
 except OSError:return None
def terminal(line):
 u=line.upper()
 if ' FAIL' in u or u.startswith(('FAIL:','FAIL ')):return 'FAIL'
 if ' PASS' in u or u.startswith(('PASS:','PASS ')):return 'PASS'
 return None
def unity(command,profile,start,steps):
 if REQUEST.exists(): raise RuntimeError('Refusing to overwrite queued request: '+str(REQUEST))
 stamp=time.time_ns(); RESULT.write_text(f'{command} RUNNING {now()}\n',encoding='utf-8')
 fd=os.open(REQUEST,os.O_CREAT|os.O_EXCL|os.O_WRONLY,0o600)
 with os.fdopen(fd,'w') as f:f.write(command)
 status(profile,'running',command,start,steps,'Waiting for Unity editor.')
 timeout=300 if command in {'crew-build','wildlife-build','forest-build','refresh'} else (300 if command in PLAY else 60); deadline=time.monotonic()+timeout; begun=False
 while time.monotonic()<deadline:
  text=fresh(RESULT,stamp); line=text.splitlines()[0] if text else ''
  if line.startswith(command+' RUNNING') or line.startswith(command+' QUEUED'):begun=True
  if line.startswith(command+' '):
   outcome=terminal(line)
   if outcome:
    if outcome=='FAIL':raise RuntimeError('Unity '+command+' failed:\n'+'\n'.join(text.splitlines()[:20]))
    return
  if begun and command in PLAY:
   paths=[ROOT/'prototype-play-result.txt',ROOT/'forest-play-result.txt']
   if command=='loaded-smoke':paths=[ROOT/'loaded-recovery-result.txt']
   for path in paths:
    artifact=fresh(path,stamp)
    if artifact:
     outcome=terminal(artifact.splitlines()[0])
     if outcome:
      if outcome=='FAIL':raise RuntimeError(path.name+': '+artifact.splitlines()[0])
      return
   if text:
    outcome=terminal(line)
    if outcome:
     if outcome=='FAIL':raise RuntimeError('Unity play validation failed: '+line)
     return
  time.sleep(.5)
 raise TimeoutError(f'Timed out after {timeout}s waiting for {command}; see {STATUS}')
def model_check(profile,start,steps,all_assets=False,environment=False):
 wildlife=profile.startswith('wildlife')
 exe=ROOT/'Builds'/('WildlifePreview' if wildlife else 'RecoveryPrototype')/'ClawCanopyPrototype.exe'
 result=exe.parent/('WildlifeChecks' if wildlife else 'EnvironmentChecks' if environment else 'ModelChecks')/'result.txt'
 if not exe.is_file():raise FileNotFoundError('Missing packaged model-check executable: '+str(exe))
 stamp=time.time_ns(); log=(VALID/'model-check-process.log').open('w',encoding='utf-8')
 status(profile,'running','environment-check' if environment else 'assets-check' if all_assets else 'model-check',start,steps,'Launching packaged check.')
 flag='-cs-wildlife-check' if wildlife else '-cs-environment-check' if environment else '-cs-assets-check' if all_assets else '-cs-model-check'
 proc=subprocess.Popen([str(exe),'-csdev',flag],cwd=str(exe.parent),stdout=log,stderr=subprocess.STDOUT)
 try:
  try:code=proc.wait(timeout=125 if environment or wildlife else 60)
  except subprocess.TimeoutExpired as e:
   proc.terminate()
   try:proc.wait(timeout=5)
   except subprocess.TimeoutExpired:proc.kill();proc.wait()
   raise TimeoutError('Packaged capture timed out') from e
 finally:
  if proc.poll() is None:proc.terminate();proc.wait(timeout=5)
  log.close()
 text=fresh(result,stamp)
 if text is None:raise RuntimeError(f'No fresh model-check result; process exit={code}: {result}')
 line=text.splitlines()[0]
 if code!=0 or not line.upper().startswith('PASS'):raise RuntimeError(f'Model check failed (exit {code}): {line}')
 artifacts=[]
 captures=[('supplied-models-living.png','standalone-models'),('supplied-models-ragdoll.png','standalone-ragdoll')]
 if environment:
  captures=[(name+'.png','standalone-'+name) for name in ['environment-night-trail','environment-night-ferns','environment-night-river','environment-neutral-inspection']]
  captures += [(f'environment-bridge-{x}.png',f'standalone-environment-bridge-{x}') for x in (0,65)]
  captures += [(f'environment-split-{mode}.png',f'standalone-environment-split-{mode}') for mode in ('dark','lit')]
  captures += [(f'environment-west-{view}.png',f'standalone-environment-west-{view}') for view in ('road','gate')]
  captures += [(f'environment-{view}.png',f'standalone-environment-{view}') for view in ('bend','grove','north-loop','bank','trail-hud','ridge-rise','ridge-fall','east-bend','ridge-overview','ambush','beam-off','beam-red','beam-white','ridge-neutral','focus-wide','focus-medium','focus-narrow','shop','pod','pad','console','launch','shore','underwater-off','underwater-lit','dark-off','dark-lit','field-menu')]
 elif all_assets:
  captures += [(f'{species}_{pose}.png',f'standalone-{species}-{pose}') for species in ['Iguanodon','Parasaurolophus','TRex'] for pose in ['living','ragdoll']]
  captures += [('forest-base.png','standalone-forest-base')]
  captures += [('forest-border-north.png','standalone-forest-border-north'),('forest-border-west.png','standalone-forest-border-west')]
 if wildlife:captures=[(s+'.png','wildlife-'+s) for s in ['Compsognathus','Pachycephalosaurus','crew-fall']]
 for name,label in captures:
  source=result.parent/name
  if source.stat().st_mtime_ns<stamp or source.stat().st_size<64 or source.read_bytes()[:8]!=b'\x89PNG\r\n\x1a\n':
   raise RuntimeError('Missing or invalid fresh model capture: '+str(source))
  captured=datetime.fromtimestamp(source.stat().st_mtime,timezone.utc).strftime('%Y-%m-%d_%H-%M-%S_UTC')
  target=ROOT/'updates'/f'{captured}_{label}.png';target.parent.mkdir(exist_ok=True)
  shutil.copy2(source,target);artifacts.append(str(target.relative_to(ROOT)))
 if environment:
  from forest_review import review
  review(artifacts)
 return artifacts
def run(profile):
 start=now(); steps=[]; status(profile,'starting','',start,steps)
 for command in PROFILES[profile]:
  item={'command':command,'state':'running','started_utc':now()};steps.append(item);status(profile,'running',command,start,steps)
  print(f'[{now()}] {profile}: {command}',flush=True)
  try:
   if command in {'wildlife-check','model-check','assets-check','environment-check'}:item['artifacts']=model_check(profile,start,steps,command=='assets-check',command=='environment-check')
   else:unity(command,profile,start,steps)
   item.update(state='passed',finished_utc=now()); print(f'[{now()}] PASS {command}',flush=True); status(profile,'running',command,start,steps)
  except Exception as e:
   item.update(state='failed',finished_utc=now(),message=str(e));status(profile,'failed',command,start,steps,str(e));print(f'FAIL {command}: {e}',file=sys.stderr,flush=True);return 1
 status(profile,'passed','',start,steps);print(f'[{now()}] Profile {profile} passed.',flush=True);return 0
def main():
 ap=argparse.ArgumentParser(description='Run a Unity recovery checkpoint profile.');ap.add_argument('profile',choices=sorted(PROFILES));args=ap.parse_args()
 try:lock()
 except RuntimeError as e:print('ERROR:',e,file=sys.stderr);return 2
 try:return run(args.profile)
 except KeyboardInterrupt:print('Interrupted; inspect checkpoint-status.json.',file=sys.stderr);return 130
 finally:unlock()
if __name__=='__main__':raise SystemExit(main())
