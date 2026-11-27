# Project decisions

## 2026-11-21: P11J discovery checkpoint recorded

Sections 1-6 of the nonlinear/periodic plan executed: inventory, dispatch
router, three bounds modules (returning unavailable), 8 focused tests pass.
Supplied inputs: 79 faces, 81% cylindrical+torus, 2/79 finite (same P11I
planar pair). No nonlinear cost assigned; planar sources unchanged. Next
implementation: cylindrical constructor on actual faces.

## 2026-11-20: P11J nonlinear/periodic repair scope approved

The user approved the nonlinear/periodic repair plan 
(2026-11-18-step-tube-unbend-nonlinear-periodic-repair.md). Execution proceeds 
inline on cylindrical → torus → B-spline surfaces using the same bounded-repair 
contract. Section 1 complete: baseline archived, NonlinearRepairInventory.cs 
created, 4 RED tests passing.

## 2026-11-18: explicitly labelled bounded repair

The user selected **"Cho phép bounded repair có báo cáo (khuyến nghị)"** for STEP
inputs with endpoint gaps or inconsistent pcurves. The question explicitly said:
the processing copy has a specified material domain, the original source remains
unchanged, feature correspondence and composed error must be proved, and the
guarantee names the repaired reference.

This authorizes implementing the AcceptedRepair route in
[the native-adoption design](superpowers/specs/2026-11-18-step-tube-unbend-native-adoption-design.md).
It does not authorize treating unknown raw-native adoption as zero, changing
the 0.05 mm acceptance, erasing small features or certifying a job before P12.
No further approval is needed for ordinary implementation/build/test work within
this contract. Execute inline; no agents, installs, GUI or machine commands.

