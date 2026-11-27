"""Save pinned public text sources; never install, import, or execute downloaded code."""
import concurrent.futures
import hashlib
import json
from pathlib import Path
import urllib.request

OUT=Path(__file__).resolve().parents[1]/'research-github'
details=json.loads((OUT/'source-details.json').read_text(encoding='utf-8'))
trees={d['key']:d['data'] for d in details if d['kind']=='tree' and 'data' in d}
selected={
 'Open-Cascade-SAS/OCCT':['README.md','dox/license.md','OCCT_LGPL_EXCEPTION.txt','src/ModelingData/TKBRep/BRepAdaptor/BRepAdaptor_Surface.hxx','src/ModelingData/TKGeomBase/GeomConvert/GeomConvert_SurfToAnaSurf.hxx','src/ModelingAlgorithms/TKTopAlgo/BRepBuilderAPI/BRepBuilderAPI_Transform.hxx','src/ModelingAlgorithms/TKBO/BRepAlgoAPI/BRepAlgoAPI_Splitter.hxx','src/ModelingAlgorithms/TKTopAlgo/BRepCheck/BRepCheck_Analyzer.hxx','dox/user_guides/step/step.md'],
 'CadQuery/OCP':['README.md','LICENSE'],
 'CadQuery/cadquery':['README.md','LICENSE','setup.py','cadquery/occ_impl/importers/__init__.py','cadquery/occ_impl/exporters/__init__.py','cadquery/occ_impl/shapes.py'],
 'gumyr/build123d':['README.md','LICENSE','pyproject.toml','src/build123d/importers.py','src/build123d/exporters.py','docs/sheet_metal/unfold.rst'],
 'tpaviot/pythonocc-core':['README.md','LICENSE'],
 'tpaviot/pythonocc-demos':['README.md','examples/core_geometry_face_recognition_from_stepfile.py','examples/core_geometry_recognize_feature.py','examples/core_topology_splitter.py','examples/core_export_step_ap203.py'],
 'FreeCAD/FreeCAD':['README.md','LICENSE','src/Mod/Part/BOPTools/SplitAPI.py','src/Mod/Part/App/TopoShapePyImp.cpp','src/Mod/Part/App/ImportStep.cpp'],
 'shaise/FreeCAD_SheetMetal':['README.md','LICENSE','SheetMetalNewUnfolder.py'],
 'CadQuery/AnalysisSitus':['README','LICENSE','src/asiAlgo/features/asiAlgo_AAG.h','src/asiAlgo/features/asiAlgo_AAG.cpp','docs/www/features/features_aag.html'],
 'EdstromFabrication/AutomaticTubeUnbender':['README.md'],
 'GregStanton/proposal-rmf-engine':['README.md','src/shapes.js'],
 'skyzwrl/bezier':['README.md','LICENSE','src/frame-table.ts'],
 'AutodeskAILab/BRepNet':['README.md','LICENSE'],
 'AutodeskAILab/UV-Net':['README.md','LICENSE'],
}
def fetch(repo,path):
    ref=trees[repo]['sha'];url=f'https://raw.githubusercontent.com/{repo}/{ref}/{path}'
    try:
        with urllib.request.urlopen(urllib.request.Request(url,headers={'User-Agent':'tube-works-public-source-research'}),timeout=40) as f:data=f.read()
        local=OUT/'sources'/repo/path;local.parent.mkdir(parents=True,exist_ok=True);local.write_bytes(data)
        return {'repo':repo,'path':path,'ref':ref,'url':url,'permalink':f'https://github.com/{repo}/blob/{ref}/{path}','local':str(local.relative_to(OUT)),'bytes':len(data),'sha256':hashlib.sha256(data).hexdigest()}
    except Exception as exc:return {'repo':repo,'path':path,'error':str(exc)}
results=[]
with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool:
    futures=[pool.submit(fetch,repo,path) for repo,paths in selected.items() for path in paths]
    for future in concurrent.futures.as_completed(futures):results.append(future.result())
(OUT/'source-fetch-manifest.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({'downloaded':sum('error' not in r for r in results),'errors':[r for r in results if 'error' in r],'bytes':sum(r.get('bytes',0) for r in results)},indent=2))
