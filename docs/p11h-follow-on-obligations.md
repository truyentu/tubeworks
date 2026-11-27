# Remaining native-material and error-budget obligations

Date: 2026-11-18. This note records existing acceptance gaps; it does not change
the material contract or assign any missing cost. The reference-homotopy slice
must be verified separately in p11h-normalization-verification.md when available.

The new normalization bound compares explicit filled closed UV references,
including complete nonlinear traces and their endpoint connectors. Six planar
cases use generated references with independently bounded projection lifts.
Neither comparison defines the native trimmed material implicitly accepted by
an importer or kernel. Reference equality and small vertex tolerance cannot set
a native-adoption cost to zero.

For each unresolved native pair the required path remains:

    source native material -> source closed reference
                          -> target closed reference -> target native material

The middle link is the reference-change bound. The first and last need a
precise material/repair contract, complete region correspondence, and a
quantitative two-way bound. A repair must specify gap trajectories, periodic
chart treatment, loop roles/orientations, and cancellation behavior. Every
accepted material witness must survive that construction. Stored 3D curves,
projected pcurves, kernel entity tolerances and raw STEP entities are separate
representations; their costs and identities must remain explicit.

The actual five-stage ledger in src/Tube.Cad/ErrorBudgetLedger.cs is:

| Stage | Required evidence still missing |
| --- | --- |
| raw-step-transfer | Complete STEP entity-to-native semantic correspondence and bounded transfer |
| normalization-material | Source/output native adoption around the now separately bounded references |
| source-carrier-datum | Bounded section/axis/CLR/sweep/tangent/marker recognition, branch stability, pose-ball membership and map sensitivity |
| unbend-assembly-material | Complete retained-feature/replacement material correspondence and compatible reference uncertainty |
| p12-step-transfer | Product AP203 export/raw re-import correspondence, exact validity and continuous translator bounds |

Each later map must also have the required Lipschitz upper so that previous
stage errors can be propagated. Taking the maximum of unrelated finite face
bounds does not compose this path. No whole-job upper is available while a
required stage or map sensitivity is unavailable.

Next implementation should first make the native-adoption contract concrete
and test its cancellation, small-hole, gap/overlap, seam and ambiguous-topology
counterexamples. It must then bind costs to actual unchanged source/reference/
target fingerprints. Reusing the reference corridor machinery is appropriate
only after the native/reference material definitions and complete correspondence
are established. The historical diagnostic AP203 is still exact-invalid on
20 faces; its existence does not open P12 product acceptance or GUI delivery.

The method-9 original/uncut regression also has 26/28 bounded closed references
and 14/42 native trim proofs. The normalization matrix in this slice concerns
the cut input's 33 unresolved normalization pairs; it must not be generalized
to those two uncut source-to-straight reference obligations. Reusing homotopy
there requires a separately bound actual face/transform pairing and regression.
