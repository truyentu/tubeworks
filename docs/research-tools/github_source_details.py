"""Download public repository trees and metadata for source inspection only."""
import concurrent.futures
import json
import urllib.parse
import urllib.request
from pathlib import Path

OUT=Path(__file__).resolve().parents[1]/'research-github'
def fetch(url):
    try:
        request=urllib.request.Request(url,headers={'User-Agent':'tube-works-public-source-research','Accept':'application/vnd.github+json'})
        with urllib.request.urlopen(request,timeout=35) as response:return {'url':url,'data':json.load(response)}
    except Exception as exc:return {'url':url,'error':str(exc)}

repos = {
    'Open-Cascade-SAS/OCCT':'master', 'CadQuery/OCP':'master', 'CadQuery/cadquery':'master',
    'gumyr/build123d':'dev', 'tpaviot/pythonocc-core':'master', 'tpaviot/pythonocc-demos':'master',
    'FreeCAD/FreeCAD':'main', 'shaise/FreeCAD_SheetMetal':'master',
    'CadQuery/AnalysisSitus':'master', 'EdstromFabrication/AutomaticTubeUnbender':'main',
    'GregStanton/proposal-rmf-engine':'main', 'skyzwrl/bezier':'main',
    'AutodeskAILab/BRepNet':'master', 'AutodeskAILab/UV-Net':'main'}
jobs=[('tree',repo,f'https://api.github.com/repos/{repo}/git/trees/{branch}?recursive=1') for repo,branch in repos.items()]
for repo in ['CadQuery/AnalysisSitus','EdstromFabrication/AutomaticTubeUnbender','GregStanton/proposal-rmf-engine','skyzwrl/bezier']:
    jobs.append(('repo',repo,'https://api.github.com/repos/'+repo))
for repo in ['Open-Cascade-SAS/OCCT','CadQuery/OCP','CadQuery/cadquery','gumyr/build123d','FreeCAD/FreeCAD','EdstromFabrication/AutomaticTubeUnbender']:
    jobs.append(('release',repo,'https://api.github.com/repos/'+repo+'/releases/latest'))
for query in ['tube unbending', 'tube bend STEP in:readme', 'FreeCAD tube unbend in:readme']:
    jobs.append(('search',query,'https://api.github.com/search/repositories?'+urllib.parse.urlencode({'q':query,'per_page':8})))
results=[]
with concurrent.futures.ThreadPoolExecutor(max_workers=5) as pool:
    futures={pool.submit(fetch,url):(kind,key) for kind,key,url in jobs}
    for future in concurrent.futures.as_completed(futures):
        kind,key=futures[future];result=future.result();result.update(kind=kind,key=key);results.append(result)
(OUT/'source-details.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
for result in results:
    kind=result['kind'];key=result['key']
    if 'error' in result:print(json.dumps({'kind':kind,'key':key,'error':result['error']}));continue
    d=result['data']
    if kind=='tree':
        paths=[x['path'] for x in d.get('tree',[]) if x['type']=='blob']
        keypaths=[p for p in paths if any(w in p.lower() for w in ['license','copying','readme','unbend','unfold','canonical','recogniz','step','transform','splitter','cylinder','torus','frame'])]
        print(json.dumps({'kind':kind,'key':key,'sha':d.get('sha'),'truncated':d.get('truncated'),'count':len(paths),'paths':keypaths[:90]},ensure_ascii=False))
    elif kind=='search':print(json.dumps({'kind':kind,'query':key,'total_count':d.get('total_count'),'items':[{k:v.get(k) for k in ['full_name','description','html_url']} for v in d.get('items',[])]},ensure_ascii=False))
    elif kind=='repo':print(json.dumps({'kind':kind,**{k:d.get(k) for k in ['full_name','default_branch','license','pushed_at','archived','fork','parent'] if k!='parent'}},ensure_ascii=False))
    else:print(json.dumps({'kind':kind,'key':key,**{k:d.get(k) for k in ['tag_name','published_at','html_url','body']},'assets':[{'name':a['name'],'size':a['size']} for a in d.get('assets',[])]},ensure_ascii=False))
