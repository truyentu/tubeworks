# P20 — Two-Phase Snapshot-Then-Parallel-Evaluate for Managed Interval Bounds

**Date:** 2026-11-27  
**Status:** Approved — Direct Execution  
**Baseline Checkpoint:** `debug_output/checks/20261127T110140594-587c94476a4b4118a8c83d0f7dfcbf56/summary.json` (`314/314` pass, `Exit 0`)

---

## 1. Architectural Goal & Safety Boundaries

Accelerate continuous/interval verification in `Tube.Cad` (`DirectionalBounds`, `BoundedFaceComparer` / `GeometryVerifier`, and `TrimHomotopyBounds` / `NormalizationReferenceVerifier`) using a strict **Two-Phase Snapshot-Then-Parallel-Evaluate** model while preserving:

1. **Absolute OCCT Thread Isolation:** Every `Macad.Occt` native/C++/CLI handle (`TopoDS_Shape`, `Geom_Surface`, `Geom_Curve`, `Geom2d_Curve`, `BRep_Tool`, `TopExp`, `BRepTools_WireExplorer`, `BRepCheck_Analyzer`) is accessed exclusively on the single calling thread inside `CadSession.Run` during **Phase 1**.
2. **Bounded Managed Parallelism:** **Phase 2** executes pure C# interval and exact-rational arithmetic over immutable snapshots via `ParallelIntervalExecutor` with `MaxDegreeOfParallelism = Math.Min(4, Math.Max(1, Environment.ProcessorCount))` to protect RAM/GC headroom alongside IDE/CAD/ECAD workloads.
3. **Bit-for-Bit Determinism:** Pre-allocated index-addressed result slots `results[i]`, immutable Phase 1 pruning thresholds (`initialHulls` / `initialWitness`), independent per-item work/projection/winding state, first-index exception determinism (`errors[minIndex]`), and sequential `0..N-1` aggregation guarantee bit-identical outputs across `MaxDegreeOfParallelism = 1` and `4`.
4. **Invariants Unchanged:** Zero edits to `NumericalPolicy.cs`, YBC kinematics, 5-stage error budget mathematics (`<= 0.05 mm`), `.NET Framework 4.8.1` zero-native isolation, or `docs/3dtube_ori.STEP` / `docs/3dtube_cut.STEP`.

---

## 2. Technical Components

### 2.1 Core Infrastructure (`src/Tube.Cad/`)
- **`ManagedGeometrySnapshots.cs` (`internal`):**
  - Immutable, handle-free C# descriptors: `ManagedSurface`, `ManagedCurve3d`, `ManagedPcurve` (`Line`, `Conic`, recursive `TrimmedCurve` bounds, and `Bezier`/`BSpline` with one-time `ControlNet` + precomputed `FlatKnots`), `ManagedVertexEndpoint`, `ManagedTrimEdge` (including pre-evaluated `ExactUv` endpoint outcomes and 3D curve/endpoint metadata), `ManagedFaceTrims`, `ManagedWireSnapshot`, `ManagedFaceSnapshot`, and `ManagedHomotopyPair`.
  - Precomputes `CachedUFlatKnots` on valid clamped 1D `ControlNet` instances so `ScalarSplineBounds`, `ExactUvEndpoint`, `ExactSplineHull`, and `TrimHomotopyBounds.Anchor` avoid repeated C++/CLI marshaling and `List<double>` knot flattening.
- **`ParallelIntervalExecutor.cs` (`internal`):**
  - Monotonic lock-free index dispatch (`Interlocked.Increment` + `stopAtIndex` upper bound) across `Math.Min(effectiveDop, count)` workers.
  - Supports cooperative `CancellationToken`, `AsyncLocal<int?>` degree override for deterministic `1 vs 4` testing, clean worker join before rethrow, and deterministic rethrow of `errors[i]` at the smallest failing index `i`.

### 2.2 Target Modules
- **Module A (`DirectionalBounds.cs` & `StepRoundTripVerifier.cs`):**
  - Phase 1 captures unique faces/edges on the single OCCT thread, computes `initialHulls` and `initialWitness` from planes, linear extrusions, ruled boundaries, 3D lines/conics, and stored vertices, and snapshots `ManagedFaceTrims` / `ControlNet` for deferred cylinders, spline surfaces, and 3D spline edges.
  - Phase 2 filters against immutable `initialHulls`/`initialWitness`, evaluates `RefinedBox`, `ScalarSurfaceBounds`, and `ScalarSplineBounds` in parallel into indexed slots, and merges `BoundInterval.Hull` and witnesses sequentially `0..N-1`. `StepRoundTripVerifier.MeasureRoundTripBoundMm` captures both shapes in Phase 1 and evaluates their deferred items in a unified parallel pass.
- **Module B (`BoundedFaceComparer.cs`, `GeometryVerifier.cs`, `TrimClosureAudit.cs`, `TrimReferenceCycles.cs`, `TrimReferenceBounds.cs`, `TrimSpanCorrespondence.cs`, `TrimSpanBounds.cs`, `AffineTrimCorrespondence.cs`, `AffineTrimBounds.cs`, `PlaneWitness.cs`, `PlanarProjectionBounds.cs`, `RepresentationBounds.cs`, `SupportLipschitzBounds.cs`, `PartitionCurveIdentity.cs`):**
  - Phase 1 in `GeometryVerifier.Verify` captures `ManagedFaceSnapshot` once per unique `TopoDS_Face` across `source`, `prefuse`, and `final` (eliminating duplicate `final[r.FinalIndex]` extraction and repeated `FaceTrims`/`WireExplorer` builds across closure/cycle/residual audits).
  - Phase 2 runs `BoundedFaceComparer.CompareManaged` in parallel for all exterior `asm` and `src` face pairs, then populates `faceCmpCache` and `rows` in exact original order while preserving `BoundedFaceComparer.Compare(TopoDS_Face, ...)`.
- **Module C (`TrimHomotopyBounds.cs`, `ReferenceWinding.cs`, `NormalizationReferenceVerifier.cs`):**
  - Phase 1 extracts `ManagedHomotopyPair` for unresolved normalization trim faces when `auditClosedReferences = true`, backed by `ManagedPcurve` (`ControlNet` + `FlatKnots`) and precomputed `ExactUv` endpoints.
  - Phase 2 runs per-face homotopy audits in parallel with isolated `ReferenceWork` (`WorkLimit = 4,194,304`, `TimeLimitSeconds = 120`), `CorridorProjection`, and `ReferenceWinding`, then appends `evidence` and `rows` in strictly ascending face-index order.

---

## 3. Verification & Acceptance Gates

1. **New Automated Checks (`tests/Tube.Checks/ParallelIntervalChecks.cs`):**
   - `Validation.ParallelBitForBitDeterminism`: Verifies 100% bit-for-bit equality (`maxDegreeOfParallelism = 1` vs `4`) of numerical bounds, `Metrics` order/values, `Witnesses`, and `Work` across Module A (`DirectionalBounds.ProjectAxes` & `MeasureRoundTripBoundMm`), Module B (`BoundedFaceComparer` & `GeometryVerifier.Verify`), and Module C (`TrimHomotopyBounds` & `NormalizationReferenceVerifier.Verify`).
   - `Validation.ParallelFirstIndexExceptionDeterminism`: Injects simultaneous failures across multiple parallel indices (including delayed lower-index failure) and proves the smallest-index `BoundUnavailable` / `CadException` always wins.
   - `Recovery.ParallelMidFlightCooperativeCancellation`: Cancels mid-flight parallel execution in `NormalizationReferenceVerifier` / `GeometryVerifier` / `TubeClient` IPC, verifying clean `OperationCanceledException` / `Cancelled` state, intact `CadInputSessionCache` master B-rep fingerprints, and zero orphaned `Tube.Worker.exe` processes.
2. **Release Gates (`Exit 0`):**
   - `scripts/Build.ps1 -Configuration Release` (`0 errors, 0 warnings`)
   - `scripts/Check.ps1 -Suite All -Configuration Release` (`100% pass`, `> 314` cases)
   - `scripts/Benchmark.ps1 -Configuration Release -Output debug_output/benchmarks/optimized-p20-parallel.json`
   - `scripts/Package.ps1 -Configuration Release`
   - Updated `PROJECT_STATUS.md` & `docs/PROJECT_STATUS.md` with Baseline vs P19 vs P20 speedup matrix.
