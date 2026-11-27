# S05b bounded topology verification — 2026-11-16

Support11/11 cases pass:
`debug_output/checks/20261115T171615853-c9fa8f25b5ef4921967d7a46ddd90170/summary.json`.
Final full regression:65executions pass,0failures in
`debug_output/checks/20261115T171937972-344a1fda06df49f89bcdd2a6c36b21da/summary.json`.
All returns2/Incomplete for unopened downstream mandatory suites; GateA is passed.
Build0 errors/6 existing facade warnings; actual net481 client targets build with
0 warnings. RED and verification logs are under
`debug_output/environment/topology-inventory-{red,review-build,verified}.txt`.

The cut solid produces49faces,138unique edges and276oriented edge occurrences;
the original produces30faces,72edges and144occurrences. Every nondegenerate edge
in both samples occurs twice. Circle metadata is copied in world coordinates.
All5cut B-spline faces remain in the same topology snapshot.

Native cylinder/torus adjacency comprises36shared circular edges in each model.
The initial24expectation was wrong: it assumed aligned half-circle seams across
adjacent surfaces. Independent traversal of source Part21 advanced-face bounds,
edge loops and oriented-edge references also yields36. Tests now cross-check the
native identity graph against that separate source graph and verify each shared
circle radius agrees with both incident support radii. Boundary piece counts are
not the number of physical tube interfaces.

Two independent coincident native cylinders remain6faces/6edges/12uses; geometric
coincidence does not merge topological identity. Each seam retains its two uses
on one face. A sphere fixture preserves both degenerate polar edges with null
3D curve metadata and real occurrence evidence. No3D adaptor is constructed for
those degenerate edges.

Inline review: the native indexed map uses OCCT IsSame identity, owns copied shape
keys until disposal, and includes placement. All explorers/current/cast/adaptor/
circle wrappers are disposed; returned metadata holds no native references.
Snapshots retain oriented edge uses and distinct incident-face projections.
Bounded parameter endpoints are diagnostic data, not certified trim coverage.

Next P06 work must merge circular boundary pieces into physical interfaces, pair
inner/outer regions and determine an unambiguous bounded open carrier chain.
Infinite support groups cannot distinguish separate coaxial straight regions;
that problem remains explicit. No centerline ordering, straight output, scope
acceptance or0.05mm geometry certificate is claimed by S05b.
