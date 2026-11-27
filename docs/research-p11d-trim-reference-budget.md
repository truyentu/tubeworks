# P11D exact restrictions and source-reference separation

The P11C supplied survey has 41 unresolved cut face pairs. Some target wires have
more edges than source wires (for example a replacement cylinder changes from
4 to 9 edge occurrences). Exact base coefficients plus an exact oriented
partition of each bounded parameter interval can prove equal traces without
requiring an edge-to-edge bijection. This is a restriction identity proof, not
a perturbation, approximate winding or unparameterized boundary-distance claim.

For each source/target loop pair, group only exactly identical pcurve bases after
unwrapping trimmed curves. A bounded edge contributes its actual finite interval.
Split at all represented endpoints. Every active interval cell must have exactly
one source and one target occurrence with the same orientation. No missing
positive-width cell or duplicate coverage is allowed. Preserve loop outer role,
orientation and unique loop correspondence. Finite closed endpoint coverage is
retained by closed intervals. UV coordinates are not reduced modulo 2*pi; changing
periodic charts is excluded. ProjectionAudited remains required on both sides.

The same matched parameter spans then bound the corresponding stored 3D curves.
Their entire native ranges must cover each span. Whole-edge endpoint vertices
need separate complete coverage; never compare an original endpoint to a new
interior split point as if they were corresponding vertices.

Official locked wrapper API provenance: Geom2d_TrimmedCurve::BasisCurve and
FirstParameter/LastParameter in
debug_output/environment/official-sources/Macad-release-Geom2d.h. Actual range
containment is checked before discarding a wrapper. SameRange is not assumed to
provide an exact arithmetic theorem.

NotebookLM query on notebook b9438774-8fa9-4a93-8d0b-99a18ee704db, conversation
10dc5f93-70e6-43b2-bb61-03156fe9ae0a, explicitly reports no indexed theorem proving
general bounded trim-domain homotopy. Its additional generated topological claims
are not accepted evidence: the returned citation discusses a touring-polygons
optimization problem. As in P11C, the implementation uses an independent narrow
identity argument and pinned API semantics instead of those unsupported claims.

Fresh P11C IPC import report records 45 RebuildPcurveOnCopy operations and 36
tolerance-update occurrences for the supplied cut. Raw imported support/3D curve
identity, normalized pcurve identity, raw STEP translator error, and validity of
the material domain are different obligations. A finite support displacement or
metadata change alone does not bound normalized material. The raw cut remains
exact-invalid; absence of a strict-valid raw domain must stay explicit.

## Conditional source support maps

Normalize the stored nominal axis T with outward intervals. Project the native
support X direction into its transverse plane and normalize it to X'; choose the
axis sign agreeing with the native support and let Y'=T' cross X'. This defines
an explicit ideal cylinder/torus frame at exact-real stored inputs. Ambiguous
orientation or zero transverse norm rejects.

For a cylinder P=O+r*X*cos(u)+r*Y*sin(u)+D*v, project O onto the stored nominal
line through C to obtain O'. Compare with Q=O'+r0*X'*cos(u)+r0*Y'*sin(u)+T'*v.
A complete bound is |O-O'| + |rX-r0X'| + |rY-r0Y'| + max|v|*|D-T'|, with each
norm and sum rounded outward. The face pcurve enclosure bounds the whole v range.

For a torus, compare the six coefficient vectors in
O + R*X*cos(u) + R*Y*sin(u) + r*X*cos(v)*cos(u) +
r*Y*cos(v)*sin(u) + r*D*sin(v). Every trigonometric factor has absolute value at
most one; the sum of coefficient-difference norms encloses the full support.
The locked Geom.h documentation states this parametric equation near line 9664.

These parameter-corresponded support bounds do not prove finite sweep coverage,
nominal section closure, topology/marker extraction, recognition branch stability
or source membership in datum pose balls. A separate complete CarrierReference
row remains null. The first supplied cut run bounds all 28 carrier support maps,
maximum about 1.103e-12 mm, but cannot upgrade the complete reference obligation.

## Composed uncertainty

For a stage whose exact map is L-Lipschitz on the covered reference domain and
whose implementation has uniform displacement at most b, a prior error e gives
eNext <= L*e+b by triangle inequality. Apply this sequentially using outward
arithmetic. Each source/target reference identity must link exactly. An absent
Lipschitz proof is represented by null, never assumed to be one. Alternative
covered regions can use max only after each complete sequential path is bounded.

The actual ledger explicitly separates raw STEP transfer, normalization material,
source carrier/datum, unbend/assembly material and P12 STEP transfer. The utility
checks composition arithmetic and reference identities; it cannot establish a
caller's geometric proof or coverage. The actual job path remains unresolved.
