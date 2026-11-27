"""Read public GitHub metadata for the tube-unbending research; never executes repo code."""
import concurrent.futures
import json
from pathlib import Path
import urllib.request
import urllib.parse

OUT = Path(__file__).resolve().parents[1] / 'research-github'
OUT.mkdir(exist_ok=True)
HEADERS = {'User-Agent': 'tube-works-public-source-research', 'Accept': 'application/vnd.github+json'}

def fetch(url):
    try:
        with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=35) as response:
            return {'url': url, 'data': json.load(response)}
    except Exception as exc:
        return {'url': url, 'error': str(exc)}

repos = ['Open-Cascade-SAS/OCCT', 'tpaviot/pythonocc-core', 'tpaviot/pythonocc-demos',
         'CadQuery/cadquery', 'CadQuery/OCP', 'gumyr/build123d', 'FreeCAD/FreeCAD',
         'shaise/FreeCAD_SheetMetal', 'trelau/AFEM', 'CadQuery/ocp-vscode',
         'AutodeskAILab/BRepNet', 'AutodeskAILab/UV-Net', 'SOFTHARD/RotationMinimizingFrames']
queries = ['tube unbend', 'pipe unbend', 'tube straightening CAD',
           'rotation minimizing frames', 'Analysis Situs']
jobs = [('repo', repo, 'https://api.github.com/repos/' + repo) for repo in repos]
jobs += [('search', query, 'https://api.github.com/search/repositories?' + urllib.parse.urlencode({'q':query, 'per_page':8})) for query in queries]

results=[]
with concurrent.futures.ThreadPoolExecutor(max_workers=5) as pool:
    futures = {pool.submit(fetch,url):(kind,key) for kind,key,url in jobs}
    for future in concurrent.futures.as_completed(futures):
        kind,key=futures[future]
        result=future.result();result.update(kind=kind,key=key);results.append(result)
(OUT/'candidate-metadata.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
for result in results:
    if 'error' in result:
        print(json.dumps({'key':result['key'],'error':result['error']}));continue
    data=result['data']
    if result['kind']=='repo':
        brief={k:data.get(k) for k in ['full_name','description','html_url','default_branch','pushed_at','archived','stargazers_count']}
        brief['license']=data.get('license');print(json.dumps(brief,ensure_ascii=False))
    else:
        print(json.dumps({'query':result['key'],'total_count':data.get('total_count'),'items':[{k:item.get(k) for k in ['full_name','description','html_url','pushed_at']} for item in data.get('items',[])]},ensure_ascii=False))
