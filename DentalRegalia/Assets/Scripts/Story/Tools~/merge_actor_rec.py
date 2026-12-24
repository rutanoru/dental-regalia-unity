import json,sys
A={'actor','move','face','exit','emote','heroAt','heroHide','place','alpha','spr','fol','evSpr','stage','cam','camTint','camScript'}
def ign(o): return o.get('op')=='se' and o.get('n')=='cursor'
def merge(new,old,path):
  out=[];j=0;oldn=[o for o in old]
  i=0
  while i<len(new):
    o=new[i]
    if o.get('op') in A: out.append(o); i+=1; continue
    if ign(o): i+=1; continue
    # 物の 旗(dg など。build_story が 捨てる)が 時刻の ずれで 増えた ときは 読み飛ばす
    if o.get('op')=='flag' and isinstance(o.get('v'),dict) and not (j<len(old) and old[j].get('op')=='flag' and old[j].get('k')==o.get('k')): i+=1; continue
    # copy old ignorable ops
    while j<len(old) and ign(old[j]): out.append(old[j]); j+=1
    if j>=len(old): raise Exception('old ended '+path)
    p=old[j]
    if p.get('op')!=o.get('op'): raise Exception('mismatch %s %s %s'%(path,json.dumps(o,ensure_ascii=False)[:80],json.dumps(p,ensure_ascii=False)[:80]))
    q=dict(p)
    if 'at' in o: q['at']=o['at']   # 仮の 時計の 時刻(台本の 始めからの ms)
    if o.get('op') in ('fade','flash','shake') and 'ms' in o: q['ms']=o['ms']
    if o.get('op')=='choice':
      q['branches']=[merge(nb,ob,path+'/c%d'%k) for k,(nb,ob) in enumerate(zip(o['branches'],p['branches']))]
    out.append(q)
    i+=1;j+=1
  while j<len(old):
    if not ign(old[j]): raise Exception('old extra '+path+json.dumps(old[j],ensure_ascii=False)[:80])
    out.append(old[j]); j+=1
  return out
for f in ['rec_main','rec_extra','rec_kid','rec_nk']:
  new=json.load(open('out/'+f+'.json')); old=json.load(open(sys.argv[1]+'/'+f+'.json'))
  sn=new.get('scripts',new); so=old.get('scripts',old)
  n=0
  for k in so:
    if 'ops' in so[k] and k in sn:
      so[k]['ops']=merge(sn[k]['ops'],so[k]['ops'],f+':'+k); n+=1
  json.dump(old,open('merged/'+f+'.json','w'),ensure_ascii=False,indent=1)
  print(f,n,len(so))
