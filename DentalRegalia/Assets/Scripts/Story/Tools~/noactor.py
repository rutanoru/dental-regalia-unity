import json,sys
A={'actor','move','face','exit','emote','heroAt','heroHide','place','alpha','spr','fol','evSpr','stage','cam','camTint','camScript','evs','see'}
T={'fade','flash','shake'}
def st(x):
  if isinstance(x,list): return [st(o) for o in x if not (isinstance(o,dict) and o.get('op') in A)]
  if isinstance(x,dict): return {k:st(v) for k,v in x.items() if k!='at' and not (k=='ms' and x.get('op') in T)}
  return x
new=st(json.load(open(sys.argv[1])))
try:
  old=json.load(open(sys.argv[2])); ch=[k for k in set(old.get('scripts',{}))|set(new.get('scripts',{})) if json.dumps(old['scripts'].get(k),sort_keys=True)!=json.dumps(new['scripts'].get(k),sort_keys=True)]
  print('台詞・旗などが 前と 変わった 台本:', len(ch), ' '.join(sorted(ch)[:40]))
except Exception as e: print('前の 基準なし', e)
json.dump(new,open(sys.argv[2],'w'),ensure_ascii=False,indent=1)