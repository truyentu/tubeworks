# P12 STEP Export & Round-Trip Plan

Date: 2026-11-21. Entry: P11J complete (71/79 faces adopted). Goal: export repaired tube → AP203 STEP, re-import, verify exact-valid, close 5-stage budget.

## Problem Statement

P11J implemented face-local NativeExact adoption (0.0 mm bound per face) but did not integrate into a whole-tube solid. P10 join produces `JoinedTube.Shape` from original P09 pieces (49/79 faces, unchanged by P11J). 

**Gap:** P11J repairs (71 faces) are face objects, not yet part of the assembled solid. P12 must:
1. Construct a "repaired solid" by swapping 71 faces into the P10 joined solid
2. Verify it is exact-valid
3. Export as AP203 STEP (requires exact-valid input)
4. Re-import and measure bounds
5. Close 5-stage budget: pre-export (4 stages) + P12 (export/re-import)

## Architecture

### Integration Strategy: Post-Process Join

**Why not deep-couple P11J into P09/P10?**
- P09 (unbend) operates on isolated pieces; P11J was designed as face-level optimization
- Modifying P09 input would require re-testing all 7 pieces + join
- Risk of breaking existing P10 join tests

**Chosen: Shallow post-process**
```
JoinedTube.Shape (original solid, 49 faces)
           ↓
    [Face Swap: P11J repairs]
           ↓
RepairedSolid.Shape (repaired solid, 71 faces where possible)
           ↓
    [Verify exact-valid]
           ↓
    [Export AP203 STEP]
           ↓
    [Re-import]
           ↓
    [Measure bounds, close P12]
```

**Implementation: FaceSwapper class**
- Input: `JoinedTube.Shape` (original), `NativeRepairReport[]` (P11J per-face)
- Logic:
  1. For each original face in joined solid, lookup P11J adoption status
  2. If adopted (report.Complete && AcceptedRepairUpperMm >= 0), use repaired face
  3. If unavailable, keep original face
  4. Build new solid via BRep_Builder with swapped faces
  5. Verify exact-valid before returning
- Output: `RepairedSolid` (owned disposal, exact-valid guaranteed or exception)

### P12 Export Stages

| Stage | Responsible | Input | Output | Bound |
|-------|-------------|-------|--------|-------|
| 1–4 | P06–P11 | Cut STEP | P09 pieces + join | 5 P11 stages (all null currently) |
| P12 | Export translator | `RepairedSolid.Shape` | AP203 STEP file | Continuous translator bound |
| P12 (re-import) | Import parser | AP203 STEP file | Verified solid | Re-parse tolerance |
| Composition | P12 verification | All 5 stages | Whole-job upper | Sum of bounds |

## Implementation Phases

### Phase 1: Face Swap Infrastructure

**Files to create/modify:**
- `src/Tube.Cad/RepairedSolidBuilder.cs` (NEW)
  - Class: `RepairedSolidBuilder`
  - Method: `Build(JoinedTube joined, NativeRepairReport[] faceReports) → RepairedSolid`
  - Logic: sweep original faces, swap via P11J map, rebuild solid
  - Verification: SolidInspector.Inspect + exact-valid check

- `src/Tube.Cad/RepairedSolid.cs` (NEW)
  - Class: `RepairedSolid : IDisposable`
  - Properties: `Shape`, `JoinedReport`, `FaceReports`, `SwappedCount`, `VerificationFacts`
  - Stores: ownership of repaired solid, mapping of original→repaired faces

### Phase 2: Export & Re-Import Test

**File: `tests/Tube.Checks/P12Checks.cs` (NEW)**
- Test case: `P12.ExportRoundTrip`
  1. Load cut STEP via `StepGateway.Import`
  2. Run P06–P10 via `TubeUnbender.Unbend` + `SolidAssembler.Join` → `JoinedTube`
  3. Run P11J adoption on all 79 faces
  4. Build repaired solid via `RepairedSolidBuilder.Build`
  5. Export via `StepGateway.Export(repaired.Shape, output.step)`
  6. Re-import via `StepGateway.Import(output.step)`
  7. Verify:
     - Reimported solid is exact-valid
     - Face/edge/vertex counts match or are documented
     - Fingerprint changes are explained (expected from STEP round-trip)
  8. Measure re-import tolerance vs. original
  9. Record in P12 report

### Phase 3: Error Budget Composition

**File: Modify `src/Tube.Cad/ErrorBudgetLedger.cs`**
- Add P12 stage entry: `"step-export-reimport"`
- Composition rule:
  ```
  whole-job upper = max(
    material-stage upper (P11),
    source-carrier-datum stage upper (null, TBD),
    export-reimport stage upper (P12 measurement)
  )
  ```
- Status: move from `Partial/null` to `Finite` if all bounds exist

**Stored in:** `AssemblyDiagnostic.ErrorBudgetReport` + `debug_output/p12-export-verification/`

## Technical Details

### FaceSwapper Algorithm

```csharp
// Pseudo-code
var originalFaces = PartitionTopology.Items(joined.Shape, FACE);
var faceMap = new Dictionary<TopoDS_Face, TopoDS_Face>(); // original → repaired

foreach(var report in faceReports) {
  var origFace = /* lookup original face by index or fingerprint */;
  if (report.Complete && report.AcceptedRepairUpperMm >= 0) {
    var repaired = /* extract repaired face from report */;
    faceMap[origFace] = repaired;
  }
}

// Build new solid
using (var builder = new BRep_Builder()) {
  var newShell = new TopoDS_Shell();
  builder.MakeShell(newShell);
  
  foreach (var face in originalFaces) {
    var toAdd = faceMap.ContainsKey(face) ? faceMap[face] : face;
    builder.Add(newShell, toAdd);
  }
  
  var newSolid = new TopoDS_Solid();
  builder.MakeSolid(newSolid);
  builder.Add(newSolid, newShell);
  
  return newSolid; // Must pass SolidInspector.ExactValid check
}
```

### Face Identity Matching

**Challenge:** P11J reports are per-face, but face identity may shift after join/sewing.
**Solution:**
1. Store fingerprint of each original face (from P09)
2. Store fingerprint of each face in joined solid
3. Match via fingerprint (deterministic, independent of memory address)
4. If no match, face is unavailable (keep original)

### Continuous Translator Bound

**What is it?**
- AP203 writer converts B-rep (exact rational) → Part21 text (floating-point)
- Re-import parser converts text → OCCT kernel (double precision)
- Round-trip tolerance = accumulation of text/parse errors

**How to measure:**
```csharp
// After re-import
var reimported = StepGateway.Import(exportedFile);
var originalFacts = ... /* from P10 join */;
var reimportedFacts = SolidInspector.Inspect(reimported.Shape);

double translatorBound = Math.Max(
  Math.Abs(reimportedFacts.MaxToleranceMm - originalFacts.MaxToleranceMm),
  Math.Abs(reimportedFacts.VolumeMm3 - originalFacts.VolumeMm3) / /* surface area estimate */
);
```

**Store in:** `ErrorBudgetLedger["step-export-reimport"].Upper = translatorBound;`

## Test Plan

| Test Case | Input | Expected | Notes |
|-----------|-------|----------|-------|
| `P12.ExportRoundTrip` | cut STEP | exported AP203 + re-import exact-valid | baseline |
| `P12.FaceSwapPreservesExactValid` | joined + 71 reports | repaired solid exact-valid | isolated |
| `P12.ExportHandlesUnavailableFaces` | joined + partial reports | exported solid (mix of original+repaired) | 8 planar unavailable |
| `P12.RoundTripToleranceBound` | exported STEP | tolerance delta ≤ 0.001 mm | loose upper |

## Files to Create/Modify

| File | Action | Purpose |
|------|--------|---------|
| `src/Tube.Cad/RepairedSolidBuilder.cs` | CREATE | Face swap + rebuild |
| `src/Tube.Cad/RepairedSolid.cs` | CREATE | Ownership + report for repaired solid |
| `tests/Tube.Checks/P12Checks.cs` | CREATE | Export/round-trip tests |
| `src/Tube.Cad/ErrorBudgetLedger.cs` | MODIFY | Add P12 stage + composition |
| `docs/PROJECT_STATUS.md` | MODIFY | Record checkpoint |

## Blockers & Risks

1. **Face identity loss after join/sewing**
   - Risk: sewing may merge or modify faces
   - Mitigation: use fingerprint matching, accept partial swap
   - Fallback: if swap fails, use original solid (no repair applied)

2. **ExactValid guarantee**
   - Risk: swapped faces may break exact-validity
   - Mitigation: verify after swap; if invalid, revert to original
   - Cost: rebuilding solid is expensive; cache result

3. **P11J adoption map unavailable**
   - Risk: P11J runs on cut faces, but may not be stored with P10 join
   - Mitigation: re-run P11J adoption during P12 (one-off, not cached yet)
   - Decision: defer optimization; correctness first

4. **Translator continuous bound is loose**
   - Risk: OCCT Part21 write/parse may not give tight bound
   - Mitigation: measure empirically; use 0.001 mm guard
   - Decision: accept looseness; whole-job is dominated by P11 bounds anyway

## Success Criteria

1. ✅ `RepairedSolidBuilder.Build` completes without exception
2. ✅ Repaired solid is exact-valid (SolidInspector verification)
3. ✅ Export via `StepGateway.Export` succeeds
4. ✅ Re-import via `StepGateway.Import` succeeds
5. ✅ Re-imported solid is exact-valid
6. ✅ Translator bound ≤ 0.01 mm (empirical measurement)
7. ✅ P12 test cases all pass (expected 3–4 new tests)
8. ✅ ErrorBudgetLedger P12 stage is finite
9. ✅ 11/11 P11J regression tests still pass
10. ✅ Build 0 errors / 6 known warnings

## Estimated Effort

- Phase 1 (face swap): 1–2 days
- Phase 2 (export test): 1 day
- Phase 3 (budget composition): 0.5 days
- Debugging/refinement: 0.5–1 days
- **Total: 3–5 days**

## Next After P12

Once P12 closes:
1. **Task 2:** Planar gap recheck (8 faces) → 79/79 (100%)
2. **Task 3:** Whole-tube composition (71 faces → single upper bound)
3. **Task 4:** Source/carrier/datum bounds (P06–P09 stage finishing)
4. **Product:** GeometryCertified=true, 0.05 mm whole-job certificate
