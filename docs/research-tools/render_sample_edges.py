"""Create a sampled edge-wireframe illustration, not a CAD solid rendering."""
import bisect
import json
import math
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
from inspect_user_step import Inspection, ROOT, OUT, sub, dot, norm, scale


def spline(s,ref):
    parts={p['type']:p['args'] for p in s.entities[ref]}
    if 'B_SPLINE_CURVE' in parts:
        base=parts['B_SPLINE_CURVE']; degree=int(base[0]);controls=base[1]
        multiplicities,knots=parts['B_SPLINE_CURVE_WITH_KNOTS'][:2]
    else:
        base=parts['B_SPLINE_CURVE_WITH_KNOTS'];degree=int(base[1]);controls=base[2]
        multiplicities,knots=base[6:8]
    weights=parts.get('RATIONAL_B_SPLINE_CURVE',[[1.]*len(controls)])[0]
    controls=[[q*w for q in s.point(p)]+[w] for p,w in zip(controls,weights)]
    full=[k for k,m in zip(knots,multiplicities) for _ in range(int(m))]
    def evaluate(u):
        k=min(len(controls)-1,bisect.bisect_right(full,u)-1)
        d=[controls[j+k-degree][:] for j in range(degree+1)]
        for r in range(1,degree+1):
            for j in range(degree,r-1,-1):
                i=j+k-degree;denom=full[j+1+k-r]-full[i]
                a=0. if denom==0. else (u-full[i])/denom
                d[j]=[(1-a)*x+a*y for x,y in zip(d[j-1],d[j])]
        v=d[degree];return [q/v[3] for q in v[:3]]
    params=sorted(set([full[degree],full[len(controls)]]+[a+(b-a)*i/8 for a,b in zip(knots,knots[1:]) for i in range(9)]))
    return [evaluate(t) for t in params]


def edge_points(s,edge):
    a=s.args(edge);p0=s.vertex_point(a[1]);p1=s.vertex_point(a[2]);curve=a[3]
    typ=s.geometry_type(curve)
    if typ=='LINE':return [p0,p1]
    if typ=='CIRCLE':
        ca=s.args(curve);p=s.placement(ca[1]);r=ca[2]
        def angle(point):
            q=sub(point,p['origin']);return math.atan2(dot(q,p['y']),dot(q,p['x']))
        t0,t1=angle(p0),angle(p1);sense=1 if a[4]=='.T.' else -1
        sweep=(sense*(t1-t0))%(2*math.pi)
        if norm(sub(p0,p1))<1e-7:sweep=2*math.pi
        return [[p['origin'][j]+r*(p['x'][j]*math.cos(t0+sense*sweep*i/96)+p['y'][j]*math.sin(t0+sense*sweep*i/96)) for j in range(3)] for i in range(97)]
    if 'B_SPLINE' in typ:return spline(s,curve)
    raise ValueError('Unsupported curve '+typ)


def main():
    inspection=json.loads((OUT/'inspection.json').read_text(encoding='utf-8'))
    carrier=json.loads((OUT/'carrier-analysis.json').read_text(encoding='utf-8'))
    models=[];warnings=[]
    for name in ('3dtube_ori.STEP','3dtube_cut.STEP'):
        s=Inspection(ROOT/'docs'/name);polylines=[]
        cutedges=set()
        if 'cut' in name:
            for patch in carrier['noncarrier_connected_face_patches']:
                for f in patch['faces']:cutedges.update(s.face_edges(f))
        for ref,parts in s.entities.items():
            if parts[0]['type']!='EDGE_CURVE':continue
            points=edge_points(s,ref)
            a=s.args(ref);v0=s.vertex_point(a[1]);v1=s.vertex_point(a[2])
            residual=min(max(norm(sub(points[0],v0)),norm(sub(points[-1],v1))),max(norm(sub(points[-1],v0)),norm(sub(points[0],v1))))
            if residual>1e-4:warnings.append({'file':name,'edge':ref,'support_curve_endpoint_mismatch_mm':residual})
            polylines.append({'edge':ref,'points':points,'is_cut_boundary':ref in cutedges})
        models.append(polylines)
    def project(p):return [p[0]-.32*p[1], -.42*p[1]-.94*p[2]]
    allpoints=[project(p) for lines in models for line in lines for p in line['points']]
    minx,maxx=min(p[0] for p in allpoints),max(p[0] for p in allpoints)
    miny,maxy=min(p[1] for p in allpoints),max(p[1] for p in allpoints)
    width,height=1600,1040;image=Image.new('RGB',(width,height),'#f6f8fb');d=ImageDraw.Draw(image)
    fontpath='C:/Windows/Fonts/segoeui.ttf'
    font=lambda n:ImageFont.truetype(fontpath,n)
    d.text((45,24),'SOLIDWORKS STEP AP203 - original and cut',font=font(32),fill='#14283f')
    d.text((45,73),'Source edge curves sampled from STEP; same projection and scale in both panels.',font=font(20),fill='#536277')
    factor=min(1450/(maxx-minx),285/(maxy-miny))
    for index,lines in enumerate(models):
        ytop=125+index*430
        d.rounded_rectangle((30,ytop,1570,ytop+405),radius=16,fill='white',outline='#d6deea',width=2)
        label='Original: 30 faces / 72 edges' if index==0 else 'Cut: 49 faces / 138 edges'
        d.text((55,ytop+15),label,font=font(25),fill='#14283f')
        def pixels(p):
            x,y=project(p);return (75+(x-minx)*factor,ytop+80+(y-miny)*factor)
        for line in sorted(lines,key=lambda q:q['is_cut_boundary']):
            d.line([pixels(p) for p in line['points']],fill='#c55320' if line['is_cut_boundary'] else '#8798ac',width=3 if line['is_cut_boundary'] else 2)
        for line in carrier['centerline_polylines']:
            d.line([pixels(p) for p in line],fill='#1478b4',width=2)
        for i,rec in enumerate(carrier['records']):
            if rec['kind']=='line':
                p=[(a+b)/2 for a,b in zip(rec['start'],rec['end'])];x,y=pixels(p)
                d.text((x,y-40),'S'+str(i//2+1),font=font(22),fill='#145a85')
        notes=(['OD 34 mm / ID 32 mm','4 straight segments + 3 bends','CLR: 100 / 150 / 150 mm','Original ideal length: 1505.310 mm'] if index==0 else ['Carrier bend faces unchanged','Cut walls include B-splines','Cuts attach to straight segments','End cuts change stock reference'])
        for j,note in enumerate(notes):
            d.text((1080,ytop+100+j*42),note,font=font(21),fill='#536277')
    d.text((45,1000),'Blue: inferred centerline   Orange: edges incident to cut/end faces   Wireframe only; not solid validation.',font=font(19),fill='#536277')
    image.save(OUT/'original-vs-cut-wireframe.png')
    result={'scope':'Sampled source edge illustration; not shaded CAD or solid validation.','source_files':[x['file'] for x in inspection['samples']],'edge_endpoint_warnings':warnings,'rendered_edges':[len(m) for m in models]}
    (OUT/'render-checks.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
    print(json.dumps(result,indent=2))


if __name__=='__main__':main()
