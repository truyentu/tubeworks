# Initial numerical policy — initial-1

All lengths mm, angles radians; classification is distinct from the0.05mm final acceptance. Implementation: `src/Tube.Domain/NumericalPolicy.cs`. Exact formulas follow master P03A. Machine epsilon=2.220446049250313e-16; no use of .NET double.Epsilon. Unit-vector orthonormality tolerance=128*RelativeFloor; source-reference projection floor=1e-6, both dimensionless.

Working guard0.005mm; Boolean additive fuzzy0; candidate sewing tolerance=RecognizeLinearMm. No kernel split/join currently calls these settings. This is an initial tested classification policy, not calibrated production metrology. All numbers are immutable after construction and can be included in reports. Invalid/nonfinite inputs and excessive required tolerance fail; acceptance is never increased automatically.

Measured cut import max entity tolerance0.000941911518231412mm yields RecognizeLinearMm0.003767646072925648. The separately computed curve/pcurve discrepancy0.0080449038352796mm exceeds the working guard; it cannot be treated as an authorized repair tolerance. A diagnostic forced SameParameter pass on a deep copy still failed exact validity (max edge tolerance0.0009892834584679425); no such repair is used in application code. See BUG_TRACKER B001.

P05 managed frame/station math can be verified independently of native GateA. Source-to-straight and inverse(output)-to-source conventions are tested with nonidentity and downstream nonplanar marker oracles, reverse start, angular offset and180degree signed arc. These algebra tests do not prove B-rep feature preservation.
