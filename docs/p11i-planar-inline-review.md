# P11I planar repair inline review

Date: 2026-11-18. Reviewed directly against the approved planar-first plan and
the requesting-code-review checklist. No agents were used, as requested by the
project instructions. The workspace has no Git repository; the preserved P11H
archive and source/binary SHA-256 manifests provide the comparison baseline.

## Findings addressed

1. **Important: candidate support alias.** A separately allocated face still
   shared the mutable `Geom_Plane` handle with source. Translating the candidate
   support changed the source BRep fingerprint. The retained behavioral RED
   reproduces this. Construction now uses `Geom_Plane.Copy()`, checks independent
   ownership and exact coefficient identity, and reads the candidate support
   back. The same mutation test passes and invalidates candidate proof reuse.
2. **Important: incomplete retained void evidence.** Polygon validation checked
   hole witnesses, but an identity repair serialized only their count. The
   retained RED requires the actual exact rational source void point. Reports
   now snapshot complete source/output polygons, material points and one void
   point for each corresponding hole, including zero-difference repairs.
3. **Important: text fingerprints lose native precision.** Independent readback
   found rounded vertex coordinates in BRep text; a one-ULP mutation retained the
   same text SHA. Local proof reuse now also checks a complete binary64 binding
   of its actual affine support/curves/ranges/vertices/tolerances. Its bytes and
   exact vertex readback are retained for an independent decoder. The legacy
   fingerprint and other comparator behavior remain unchanged. This affine
   binding must not be generalized to nonlinear proofs without extending its
   complete representation coverage.

## Reviewed obligations

- Full simple outer/hole validation, exact trace separation and filled-set
  residual cover, rather than boundary-distance sampling.
- Separate filled-void bounds so nearby material cannot hide a moved hole.
- Complete affine curve restrictions, native endpoint coverage, every source
  vertex and actual candidate support/pcurve/curve/vertex readback.
- Independent candidate plane, curves and vertices; source remains unchanged.
  Private candidates are disposed on all unsuccessful construction exits.
- Source/candidate fingerprint rechecks before budget composition; foreign or
  changed identities and disposed candidates cannot supply a repair path.
- Explicit nullable missing stages and conditional pre-export/AP203 scopes;
  sequential costs use the existing outward composer, not their maximum.
- Caller-provided stage values never become actual job evidence. The source-file
  SHA is supplied by the upstream importer/caller; this face-local construction
  does not prove the STEP-byte-to-native transfer. That separate obligation is
  deliberately unavailable in an actual job budget.
- No default importer/worker integration, net481 protocol change, tolerance
  relaxation, small-feature deletion, GUI action or machine command.

The final focused verification and independent native readback pass. The
implementation is suitable for the internal opt-in planar construction slice.
This is not a product acceptance
review. Nonlinear/periodic material construction, common interfaces and complete
tube coverage, raw STEP transfer, source/carrier/datum sensitivity, assembly and
actual P12 evidence remain outstanding obligations. Full P11 stays Partial.

Verification outcomes and exact manifests are recorded separately in
[the verification report](p11i-planar-repair-verification.md).
