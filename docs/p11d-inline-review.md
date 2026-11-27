# P11D inline correctness review

Implementation was reviewed inline under the existing authorized design. No
subagents, dependency replacement, Git operation or machine action was used.

| Obligation | Resolution / remaining limit |
|---|---|
| Splitting must preserve the whole pcurve trace | Exact unwrapped bases, actual wrapper containment, shared finite endpoints and exactly one oriented occurrence per active interval cell. Gaps/overlaps of even one ULP reject. No periodic coordinate reduction. |
| Holes and material roles must survive | Unique loop pairing retains outer role and loop orientation. Existing lost-hole/reversed-loop negatives remain. ProjectionAudited is still mandatory. |
| A new split vertex has no original vertex partner | Bound each original and new endpoint against the opposite full 3D curve at the common parameter. The 0.002 mm split-vertex mutation is included. Additional stored internal vertices reject until separately bounded. |
| All actual 3D edge ranges must be covered | Span fallback requires exact pcurve/3D range agreement on each edge. Restriction wrappers contain the complete interval; nonidentity locations reject. |
| Copy history is not oriented-occurrence history | ModifiedShape is reoriented to the source occurrence, following the existing PartitionedTube pattern. Complete face/wire/edge/vertex child coverage is checked. |
| Unchanged 3D data does not prove normalization material | Support/3D/trim rows remain separate. Actual cut: 45 pcurve rebuilds, 16 exact material trim pairs and 33 unresolved; raw exact-invalid status prevents a complete normalization bound. Raw STEP transfer is separately null. |
| Source support maps do not prove bounded source sections | Each native cylinder/torus maps to an explicit ideal support from stored radius/axis/center coefficients. Swept trim, sweep/interface/marker uncertainty and section completeness remain unresolved. |
| Stage bounds cannot be combined by max | Path composition uses eNext <= L*ePrevious + stageUpper with outward arithmetic. Missing displacement or growth, incompatible references, duplicate stage IDs, incomplete alternative regions and nonfinite sums reject. Max is used only for explicitly covered alternative paths. |
| A budget utility cannot establish its supplied proofs | The composer explicitly states its conditional evidence contract. Actual job ledger includes five unavailable path obligations; no local bound is substituted for them. |
| Evidence must refer to the actual processing source | Native normalization audit fingerprint is checked before face comparison. A foreign-reference regression returns Failed. Audit records are immutable data; raw native inputs remain unchanged. |

The first real integrated cut run still has 39/80 verified trim pairs and no
exact-restriction fallback matches. Synthetic split/wrapper support must not be
reported as resolving any of the remaining 41 pairs. Full acceptance remains
Partial. Final Release build passes with 0 errors / 6 known facade warnings;
separate net481 x86/x64 builds have 0 errors/warnings. All passes 190 executions,
including 51 Validation cases and all three actual diagnostic IPC runtimes, with
zero failures. Only RoundTrip/Recovery are NotRun; All remains Incomplete/exit2.
The final cut again has 39/80 trim matches, zero restriction fallback matches,
16/49 normalization material matches and null whole-job/material uppers.

Readback review checked restriction coverage, endpoint/interior-vertex guards,
copy-history occurrence orientation, separate support/material semantics and
conditional composer/reference contracts. Evidence collection passes 319 checks
and binds source/binary/input hashes to the final build. See
[verification](p11d-verification.md) and
[collected results](trim-reference-budget-fixture-results.json).
