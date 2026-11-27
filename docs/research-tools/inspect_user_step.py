"""Read-only forensic inspection of the two supplied Part 21 files.

This is a bounded research utility, not a STEP translator, geometry kernel,
schema validator, or production tube recognizer. It never changes input files.
"""
from collections import Counter, defaultdict
import hashlib
import json
import math
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "docs" / "sample-step-inspection"
TOKEN = re.compile(r"\s+|/\*.*?\*/|END-ISO-10303-21|ISO-10303-21|'(?:''|[^'])*'|#[0-9]+|[A-Za-z_][A-Za-z_0-9]*|\.[A-Za-z_][A-Za-z_0-9]*\.|[+-]?(?:\d+\.?\d*|\.\d+)(?:[Ee][+-]?\d+)?|[(),;=*$]", re.S)


def sub(a, b): return [x-y for x, y in zip(a, b)]
def dot(a, b): return sum(x*y for x, y in zip(a, b))
def scale(a, s): return [x*s for x in a]
def norm(a): return math.sqrt(dot(a, a))
def cross(a, b): return [a[1]*b[2]-a[2]*b[1], a[2]*b[0]-a[0]*b[2], a[0]*b[1]-a[1]*b[0]]
def unit(a): return scale(a, 1/norm(a))


def canonical_axis(a):
    a = unit(a)
    for v in a:
        if abs(v) > 1e-9:
            return a if v > 0 else scale(a, -1)
    raise ValueError("Zero axis")


class Inspection:
    def __init__(self, path):
        self.path = path
        self.raw = path.read_bytes()
        self.text = self.raw.decode("ascii")
        self.tokens = []
        end = 0
        for match in TOKEN.finditer(self.text):
            if match.start() != end:
                raise ValueError(f"Unrecognized syntax at {end}: {self.text[end:match.start()]!r}")
            end = match.end()
            value = match.group()
            if not value.isspace() and not value.startswith("/*"):
                self.tokens.append(value)
        if end != len(self.text):
            raise ValueError("Unrecognized trailing bytes")
        self.entities = {}
        self.header = {}
        self.pos = 0
        while self.pos < len(self.tokens):
            t = self.tokens[self.pos]
            if re.fullmatch(r"#\d+", t):
                self.pos += 1
                self.consume("=")
                if self.peek() == "(":
                    self.consume("(")
                    parts = []
                    while self.peek() != ")": parts.append(self.typed())
                    self.consume(")")
                else:
                    parts = [self.typed()]
                self.consume(";")
                if t in self.entities: raise ValueError("Duplicate entity " + t)
                self.entities[t] = parts
            elif t in ("FILE_NAME", "FILE_DESCRIPTION", "FILE_SCHEMA"):
                part = self.typed()
                self.header[part["type"]] = part["args"]
                self.consume(";")
            else:
                self.pos += 1

    def peek(self): return self.tokens[self.pos]
    def consume(self, value):
        actual = self.peek()
        if actual != value: raise ValueError(f"Expected {value}, found {actual}")
        self.pos += 1

    def typed(self):
        name = self.peek()
        self.pos += 1
        return {"type": name, "args": self.values()}

    def values(self):
        self.consume("(")
        values = []
        while self.peek() != ")":
            token = self.peek()
            if token == "(": value = self.values()
            elif re.fullmatch(r"[A-Za-z_][A-Za-z_0-9]*", token): value = self.typed()
            else:
                self.pos += 1
                if token.startswith("'"): value = token[1:-1].replace("''", "'")
                elif re.fullmatch(r"[+-]?(?:\d+\.?\d*|\.\d+)(?:[Ee][+-]?\d+)?", token): value = float(token)
                else: value = token
            values.append(value)
            if self.peek() == ",": self.pos += 1
            elif self.peek() != ")": raise ValueError("Expected comma")
        self.consume(")")
        return values

    def part(self, ref, name=None):
        parts = self.entities[ref]
        if name is None: return parts[0]
        return next(x for x in parts if x["type"] == name)

    def args(self, ref): return self.part(ref)["args"]
    def point(self, ref): return self.args(ref)[1]

    def geometry_type(self, ref):
        names = [p["type"] for p in self.entities[ref]]
        for name in ("RATIONAL_B_SPLINE_SURFACE", "B_SPLINE_SURFACE_WITH_KNOTS", "RATIONAL_B_SPLINE_CURVE", "B_SPLINE_CURVE_WITH_KNOTS"):
            if name in names: return name
        return names[0]

    def placement(self, ref):
        a = self.args(ref)
        z = self.point(a[2]) if a[2] != "$" else [0., 0., 1.]
        x = self.point(a[3]) if a[3] != "$" else [1., 0., 0.]
        z = unit(z)
        x = unit(sub(x, scale(z, dot(x, z))))
        return {"origin": self.point(a[1]), "z": z, "x": x, "y": cross(z, x)}

    def faces(self):
        return {k: v[0]["args"] for k, v in self.entities.items() if v[0]["type"] == "ADVANCED_FACE"}

    def face_edges(self, face):
        result = []
        for bound in self.args(face)[1]:
            loop = self.args(bound)[1]
            for oe in self.args(loop)[1]:
                result.append(self.args(oe)[3])
        return result

    def vertex_point(self, ref): return self.point(self.args(ref)[1])

    def surface_descriptor(self, ref):
        typ = self.geometry_type(ref)
        a = self.args(ref)
        if typ not in ("CYLINDRICAL_SURFACE", "TOROIDAL_SURFACE", "PLANE"):
            return {"type": typ}
        p = self.placement(a[1])
        axis = canonical_axis(p["z"])
        origin = p["origin"]
        if typ == "CYLINDRICAL_SURFACE":
            origin = sub(origin, scale(axis, dot(origin, axis)))
        elif typ == "PLANE":
            origin = scale(axis, dot(origin, axis))
        return {"type": typ, "origin": origin, "axis": axis, "radii": a[2:]}

    def fingerprint(self, ref, cache=None):
        if cache is None: cache = {}
        if ref in cache: return cache[ref]
        def transform(value):
            if isinstance(value, str) and value.startswith("#"):
                return self.fingerprint(value, cache)
            if isinstance(value, float): return round(value, 8)
            if isinstance(value, list): return [transform(v) for v in value]
            if isinstance(value, dict): return {k: transform(v) for k,v in value.items()}
            return value
        value = transform(self.entities[ref])
        digest = hashlib.sha256(json.dumps(value, sort_keys=True).encode()).hexdigest()
        cache[ref] = digest
        return digest

    def inspect(self):
        counts = Counter(p["type"] for parts in self.entities.values() for p in parts)
        missing = set()
        def references(v):
            if isinstance(v,str) and re.fullmatch(r"#\d+",v) and v not in self.entities: missing.add(v)
            if isinstance(v,list):
                for x in v: references(x)
            if isinstance(v,dict):
                for x in v.values(): references(x)
        references(list(self.entities.values()))
        faces = self.faces()
        edge_faces = defaultdict(list)
        bad_loops = []
        for face, a in faces.items():
            for edge in self.face_edges(face): edge_faces[edge].append(face)
            for bound in a[1]:
                loop = self.args(bound)[1]
                endpoints = []
                for oe in self.args(loop)[1]:
                    oa = self.args(oe)
                    ea = self.args(oa[3])
                    pair = (ea[1], ea[2])
                    endpoints.append(pair if oa[4] == ".T." else pair[::-1])
                if any(endpoints[i][1] != endpoints[(i+1)%len(endpoints)][0] for i in range(len(endpoints))):
                    bad_loops.append({"face":face,"loop":loop})
        groups=[]
        for face,a in faces.items():
            descriptor = self.surface_descriptor(a[2])
            match=None
            for group in groups:
                d=group["descriptor"]
                if d["type"]!=descriptor["type"]:continue
                if "origin" not in d:continue
                if norm(sub(d["origin"],descriptor["origin"]))<1e-6 and norm(sub(d["axis"],descriptor["axis"]))<1e-8 and len(d["radii"])==len(descriptor["radii"]) and all(abs(x-y)<1e-6 for x,y in zip(d["radii"],descriptor["radii"])):
                    match=group;break
            if match is None:
                match={"descriptor":descriptor,"faces":[],"surfaces":[]};groups.append(match)
            match["faces"].append(face)
            match["surfaces"].append(a[2])
        for g in groups:
            vertices=set()
            for face in g["faces"]:
                for edge in self.face_edges(face): vertices.update(self.args(edge)[1:3])
            g["boundary_vertices"]={v:self.vertex_point(v) for v in sorted(vertices)}
        adjacency=defaultdict(set)
        for fs in edge_faces.values():
            for f in fs:adjacency[f].update(set(fs)-{f})
        pending=set(faces); components=[]
        while pending:
            stack=[pending.pop()];comp=[]
            while stack:
                f=stack.pop();comp.append(f)
                for other in adjacency[f]&pending:pending.remove(other);stack.append(other)
            components.append(comp)
        summaries=[]
        for face,a in faces.items():
            surf=self.geometry_type(a[2])
            incident=set()
            for edge in self.face_edges(face):incident.update(edge_faces[edge])
            summaries.append({"face":face,"surface":a[2],"surface_type":surf,"bounds":len(a[1]),"edge_occurrences":len(self.face_edges(face)),"same_sense":a[3],"adjacent_faces":sorted(incident-{face})})
        return {"file":str(self.path.relative_to(ROOT)),"bytes":len(self.raw),"sha256":hashlib.sha256(self.raw).hexdigest(),"header":{"description":self.header["FILE_DESCRIPTION"],"schema":self.header["FILE_SCHEMA"],"originating_system":self.header["FILE_NAME"][5],"preprocessor":self.header["FILE_NAME"][4]},"entity_count":len(self.entities),"type_counts":dict(sorted(counts.items())),"missing_references":sorted(missing),"edge_occurrence_histogram":dict(Counter(len(v) for v in edge_faces.values())),"loop_vertex_reference_mismatches":bad_loops,"face_component_sizes":[len(c) for c in components],"surface_groups":groups,"face_summaries":summaries,"solid_declarations":{k:v[0]["args"] for k,v in self.entities.items() if v[0]["type"]=="MANIFOLD_SOLID_BREP"},"unit_contexts":{k:v for k,v in self.entities.items() if any(p["type"] in ("GLOBAL_UNIT_ASSIGNED_CONTEXT","GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT","UNCERTAINTY_MEASURE_WITH_UNIT") for p in v)}}


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    samples = [Inspection(ROOT/"docs"/name) for name in ("3dtube_ori.STEP","3dtube_cut.STEP")]
    results=[sample.inspect() for sample in samples]
    # Recursive fingerprints follow geometry dependencies without relying on IDs.
    # An unequal fingerprint is inconclusive: placements/reparameterization and
    # representation choices can differ even for the same geometric object.
    original,cut=samples
    original_by_type=defaultdict(set)
    for k,v in original.entities.items():
        if v[0]["type"] in ("ADVANCED_FACE","EDGE_CURVE","CYLINDRICAL_SURFACE","TOROIDAL_SURFACE","PLANE"):
            original_by_type[v[0]["type"]].add(original.fingerprint(k))
    comparison=[]
    for k,v in cut.entities.items():
        typ=v[0]["type"]
        if typ in original_by_type:
            comparison.append({"entity":k,"type":typ,"same_recursive_fingerprint_as_original":cut.fingerprint(k) in original_by_type[typ]})
    output={"scope":"Read-only declaration/reference inspection; no kernel, schema conformance or solid validity certification.","samples":results,"recursive_comparison":comparison}
    (OUT/"inspection.json").write_text(json.dumps(output,ensure_ascii=False,indent=2),encoding="utf-8")
    for r in results:
        print(json.dumps({k:v for k,v in r.items() if k not in ("surface_groups","face_summaries","unit_contexts")},ensure_ascii=True,indent=2))
    print('MATCHES',json.dumps({typ:dict(Counter(x['same_recursive_fingerprint_as_original'] for x in comparison if x['type']==typ)) for typ in original_by_type},indent=2))
