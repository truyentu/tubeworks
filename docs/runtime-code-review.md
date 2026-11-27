# Inline review of runtime foundation

Post-restart update2026-11-15: net481 runtime issue is closed by actual x86/x64 tests (4 each), Release533325. The inactive-runtime note at the end describes the earlier review state. Other open issues remain; see post-reboot-verification.md.

Reviewed implementation against native execution slice, master P01–P05 and safety/ownership rules. This was an inline review; user instructions prohibit delegation. No claim of independent reviewer approval or production readiness.

Findings addressed:

- DCS JSON reader accepts a trailing root value: reproduced by failing protocol regression; explicit balanced single-object boundary check now rejects it before deserialization.
- Inch conversion defines both assigned inch and underlying metric units: reproduced using a real OCCT INCH export. Unit resolution now follows each advanced B-rep representation's assigned context, then conversion graph; unused/base definitions are not treated as conflicting active units.
- Dependency selection should not trust a replaceable output JSON: the SHA256 list is now embedded in Tube.Cad. Individual local PE architecture/hash checks precede native calls; loaded CAD module paths are checked.
- Invalid reply correlation must invalidate a transport session: validation failure before a fully matched reply now closes its owned session. Valid remote operation errors can be reported without corrupting framing.
- Disposing client/worker concurrently must not double-close process ownership: Interlocked guards added; integration case covers concurrent Dispose. Current-process module inspection also disposes its Process wrapper.
- net481 x64 matrix build infers a runtime RID absent from normal restore: explicit empty RuntimeIdentifier keeps Framework build platform selection independent. Both resulting PE architectures are checked with dumpbin.

Open issues are explicit in BUG_TRACKER and gate-a-acceptance.json: cut exact validation/roundtrip, genuine external-reference fixture, inactive net481 runtime, prebuilt bridge facade warnings and clean deployment. No geometry-certification/UI tasks are declared complete by this review.
