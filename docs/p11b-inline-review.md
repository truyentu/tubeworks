# P11B inline technical review

Reviewed against the approved spec/master plan and the datum-bounds slice.
No subagent, Git repository initialization or worktree was used, in accordance
with the user's project instructions.

| Finding | Resolution/evidence |
|---|---|
| Small arithmetic bounds could hide carrier extraction uncertainty | Mandatory CarrierReference remains unresolved in every actual job. Scope/reference text accompanies the arithmetic report. |
| Max of stage bounds is not an end-to-end error bound | Mandatory ErrorBudget; job upper is taken only from a complete-path budget when all other metrics are finite. RED/GREEN includes two sequential0.03mm stages and a0.06mm total upper. |
| Reusing datum constructors could duplicate their mistakes | Independent interval norms, trig polynomials and Rodrigues reconstruction; no Frame.Initial/AroundArc, GeometryMath.BendLength, StationedTransform or Math.Sin/Cos call in the verifier. Fixed-coordinate nonplanar axes are the test oracle. |
| Single-line terminal indices are both0 | Infer source orientation from a signed interval tangent dot product; fixed reverse-B+90degree test. |
| Duplicate terminal ownership could throw LINQ instead of reporting failure | Count owners before Single; mandatory failed correspondence report and regression case. |
| Frame/clocking distance has domain assumptions | Clocking is paired angular displacement, not circle Hausdorff. Whole pose states a ball centered at the actual frame origin; CarrierReference/Section must prove membership before job use. |
| Projection branch or large angles may lack a tight proof | Straddling reference branch, unresolved normalization and angles outside[-8,8]radians explicitly return Unverified. No hidden fallback. |

## Arithmetic review

All finite stored doubles are treated as exact real input coefficients. Existing
BoundInterval operations expand elementary arithmetic/sqrt outward, with explicit
nonnegative square-norm intersections. Unit vectors divide only by a strictly
positive interval lower bound above the relevant policy guard.

The initial ideal axes form a proper orthonormal basis over the reals. Each
Rodrigues step uses a normalized axis and real sine/cosine enclosed by an
independent Taylor interval, so it preserves that property. Downstream axes are
propagated rather than reinitialized. Start/end locations are independently
reconstructed from carrier endpoints/terminal markers; arc closure and straight
tangent compatibility receive their own displacement metrics.

For q=p-o_actual with |q|<=rho, subtracting actual and ideal maps gives a
translation/station term plus row-axis errors times q. The ideal frame has operator
norm1; therefore originError+stationError+rho*sum(axisErrors) is a valid upper
on that explicitly declared ball. It does not establish ball membership.

Trig recurrence includes sine terms through degree81 and cosine through degree80.
Taylor's zero next coefficients allow remainders B^83/83! and B^82/82!. Those
remainders are themselves enclosed with outward arithmetic and intersected with
the known sine/cosine range[-1,1]. Fixed work is finite; loose bounds do not pass.

## Evidence limits

The locked IEEE binary64 runtime/preserved-subnormal assumption is retained and
covered by the existing arithmetic oracle. No general exact-real kernel or
universal transcendental library is claimed. Native fixtures, mutations and tests
support this implementation; they do not prove source STEP translation, geometric
recognition, trim semantics or a manufacturing tolerance.

Remaining P11 obligations and the fresh trim survey are recorded in
[discovery](research-p11c-trim-envelope.md). No P12 publication or application
completion is inferred from this review. Final regression and delivery audit are
linked by [verification](p11b-verification.md).
