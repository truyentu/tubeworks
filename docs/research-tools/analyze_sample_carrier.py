"""Derive ideal carrier measurements from the supplied original's analytic faces.

Bounded inspection only. Requires paired analytic cylinder/torus surfaces and
unmodified bend topology; never creates or exports a modified B-rep solid.
"""
from collections import defaultdict
import json
import math
from pathlib import Path
from inspect_user_step import Inspection, ROOT, OUT, sub, dot, scale, norm, unit, cross


def add(a,b):return [x+y for x,y in zip(a,b)]


def analyze():
    inspection=json.loads((OUT/'inspection.json').read_text(encoding='utf-8'))
    samples=[Inspection(ROOT/'docs'/name) for name in ('3dtube_ori.STEP','3dtube_cut.STEP')]
    groups=[]
    for g in inspection['samples'][0]['surface_groups']:
        d=g['descriptor']
        if d['type'] not in ('CYLINDRICAL_SURFACE','TOROIDAL_SURFACE'):continue
        target=next((q for q in groups if q['kind']==d['type'] and norm(sub(q['origin'],d['origin']))<1e-6 and norm(sub(q['axis'],d['axis']))<1e-8),None)
        if target is None:
            target={'id':len(groups),'kind':d['type'],'origin':d['origin'],'axis':d['axis'],'faces':[],'vertices':{},'major_radius':d['radii'][0] if d['type']=='TOROIDAL_SURFACE' else None}
            groups.append(target)
        target['faces']+=g['faces'];target['vertices'].update(g['boundary_vertices'])
    fgroup={f:g['id'] for g in groups for f in g['faces']}
    for g in groups:
        adj=set()
        for f in inspection['samples'][0]['face_summaries']:
            if f['face'] in g['faces']:adj.update(fgroup[a] for a in f['adjacent_faces'] if a in fgroup and fgroup[a]!=g['id'])
        g['neighbors']=sorted(adj)
        if g['kind']=='CYLINDRICAL_SURFACE':
            vals=[dot(sub(v,g['origin']),g['axis']) for v in g['vertices'].values()]
            g['line_limits']=[min(vals),max(vals)];g['length']=max(vals)-min(vals)
            g['ends']=[add(g['origin'],scale(g['axis'],t)) for t in g['line_limits']]
    ends=[g for g in groups if len(g['neighbors'])==1]
    assert len(ends)==2 and len(groups)==7, 'This bounded inspection expects the supplied open seven-segment carrier.'
    start=min(ends,key=lambda g:min(norm(p) for p in g['ends']))
    ordered=[];previous=None;g=start
    while True:
        ordered.append(g)
        nxt=[i for i in g['neighbors'] if i!=previous]
        if not nxt:break
        assert len(nxt)==1
        previous,g=g['id'],groups[nxt[0]]
    # Select the endpoint nearest each torus carrier circle using plane/radius
    # residuals. Use the preceding line tangent to choose the signed bend axis.
    current=min(start['ends'],key=norm)
    station=0.;records=[];polyline=[]
    for index,g in enumerate(ordered):
        if g['kind']=='CYLINDRICAL_SURFACE':
            p0=min(g['ends'],key=lambda p:norm(sub(p,current)))
            p1=max(g['ends'],key=lambda p:norm(sub(p,p0)))
            record={'kind':'line','group_id':g['id'],'start':p0,'end':p1,'length_mm':g['length'],'tangent':unit(sub(p1,p0))}
            polyline.append([p0,p1]);current=p1
        else:
            nextline=ordered[index+1]
            def residual(p):
                q=sub(p,g['origin']);return abs(dot(q,g['axis']))+abs(norm(q)-g['major_radius'])
            p0=current;p1=min(nextline['ends'],key=residual)
            u=unit(sub(p0,g['origin']));v=unit(sub(p1,g['origin']))
            axis=g['axis']
            if dot(cross(axis,u),records[-1]['tangent'])<0:axis=scale(axis,-1)
            theta=math.atan2(dot(axis,cross(u,v)),dot(u,v))%(2*math.pi)
            angles=[]
            for point in g['vertices'].values():
                q=sub(point,g['origin']);q=sub(q,scale(axis,dot(q,axis)));q=unit(q)
                angle=math.atan2(dot(axis,cross(u,q)),dot(u,q))%(2*math.pi)
                if abs(angle-2*math.pi)<1e-8:angle=0.
                angles.append(angle)
            assert max(angles)<=theta+1e-7, 'Trim vertices do not fit selected sweep.'
            assert residual(p0)<1e-6 and residual(p1)<1e-6
            next_tangent=nextline['axis']
            if dot(next_tangent,sub(max(nextline['ends'],key=lambda p:norm(sub(p,p1))),p1))<0:
                next_tangent=scale(next_tangent,-1)
            outlet_residual=norm(sub(cross(axis,v),next_tangent))
            assert outlet_residual<1e-8
            pts=[]
            for i in range(65):
                t=theta*i/64
                rv=add(scale(u,math.cos(t)),scale(cross(axis,u),math.sin(t)))
                pts.append(add(g['origin'],scale(rv,g['major_radius'])))
            polyline.append(pts)
            record={'kind':'arc','group_id':g['id'],'start':p0,'end':p1,'center':g['origin'],'axis':axis,'clr_mm':g['major_radius'],'angle_degrees':math.degrees(theta),'length_mm':g['major_radius']*theta,'trim_vertex_angle_range_degrees':[math.degrees(min(angles)),math.degrees(max(angles))],'tangency_residual':norm(sub(cross(axis,u),records[-1]['tangent'])),'outlet_tangency_residual':outlet_residual}
            current=p1
        record['station_start_mm']=station;station+=record['length_mm'];record['station_end_mm']=station;records.append(record)
    # Assign unchanged carrier supports in cut file to original physical groups.
    cut=samples[1];cutdata=inspection['samples'][1]
    cut_face_group={}
    for sg in cutdata['surface_groups']:
        d=sg['descriptor']
        if d['type'] not in ('CYLINDRICAL_SURFACE','TOROIDAL_SURFACE'):continue
        if d['type']=='CYLINDRICAL_SURFACE' and not any(abs(d['radii'][0]-r)<1e-6 for r in (16.,17.)):continue
        for g in groups:
            if d['type']==g['kind'] and norm(sub(d['origin'],g['origin']))<1e-6 and norm(sub(d['axis'],g['axis']))<1e-8 and (d['type']!='TOROIDAL_SURFACE' or abs(d['radii'][0]-g['major_radius'])<1e-6):
                for f in sg['faces']:cut_face_group[f]=g['id']
    noncarrier={f['face'] for f in cutdata['face_summaries']} - set(cut_face_group)
    fsummary={f['face']:f for f in cutdata['face_summaries']}
    patches=[]
    while noncarrier:
        stack=[noncarrier.pop()];component=[];anchors=set();vertices=set()
        while stack:
            f=stack.pop();component.append(f)
            for e in cut.face_edges(f):vertices.update(cut.args(e)[1:3])
            for neighbor in fsummary[f]['adjacent_faces']:
                if neighbor in cut_face_group:anchors.add(cut_face_group[neighbor])
                if neighbor in noncarrier:noncarrier.remove(neighbor);stack.append(neighbor)
        patch={'faces':sorted(component),'surface_types':sorted(fsummary[f]['surface_type'] for f in component),'carrier_groups':sorted(anchors)}
        if len(anchors)==1:
            gid=next(iter(anchors));rec=next(x for x in records if x['group_id']==gid)
            if rec['kind']=='line':
                stations=[rec['station_start_mm']+dot(sub(cut.vertex_point(v),rec['start']),rec['tangent']) for v in vertices]
                patch['boundary_vertex_station_range_mm']=[min(stations),max(stations)]
                patch['boundary_vertex_clearance_to_line_ends_mm']=[min(stations)-rec['station_start_mm'],rec['station_end_mm']-max(stations)]
        patches.append(patch)
    result={'scope':'Ideal analytic carrier inferred from original file; cut patch ranges use boundary vertices only, not certified global curve/surface extrema. No unbend/export performed.','records':records,'ideal_original_centerline_length_mm':station,'centerline_polylines':polyline,'groups':groups,'cut_face_group':cut_face_group,'noncarrier_connected_face_patches':patches}
    (OUT/'carrier-analysis.json').write_text(json.dumps(result,indent=2),encoding='utf-8')
    print(json.dumps({k:v for k,v in result.items() if k not in ('groups','centerline_polylines','cut_face_group')},indent=2))


if __name__=='__main__':analyze()
