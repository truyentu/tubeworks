# P11E stored circle phase bounds

Date: 2026-11-17. Scope: independent continuous bounds for circle coefficients
in exact affine trim comparisons. This does not prove nonidentical UV material
domains, normalization displacement, source recognition or end-to-end accuracy.

## Observed failure

The actual cut at B/90 has four comparisons with Verified exact UV coverage and
finite surface bounds but unavailable 3D boundary bounds. The old coefficient
evaluation calls IntervalTrig.SinCos on an exact-dyadic origin enclosure outside
[-8,8]. The saved RED test rejects for that reason, before production changes:
[case](../debug_output/checks/20261117T020826527-48efb511f4184df5a8b357c4f4478d20/Validation.json).

The regions are piece-6/final-35/assembly, piece-6/final-35/source-15,
piece-6/final-1/assembly and piece-6/final-1/source-16. This is a coefficient
evaluation limitation, independent of the still-unresolved 26 cut trim domains.

## Source assessment

Notebook b9438774-8fa9-4a93-8d0b-99a18ee704db was queried first, query
571ed1e3b831, conversation10dc5f93-70e6-43b2-bb61-03156fe9ae0a. The response
does not identify an indexed interval theorem or provide primary citations.
It discusses standard double-angle identities but also gives an incorrect
numeric value/sign for sin(9.42477796076938). Its numeric recommendations are
not used as evidence. The construction below is independently derived from
the elementary real identities and existing outward arithmetic.

For that exact stored binary64 phase, a separate rational computation encloses
sine in [3.6739403974420594e-16,3.67394039744206e-16]. The phase is not replaced
by an intended multiple of pi. Existing exact UV coverage still never uses a
rounded periodic modulo.

## Inclusion argument

Let X contain the stored real phase. For original abs endpoints <=2^20, form
X(j+1)=outward(X(j)*0.5) until abs endpoints <=1. Stop after at most21 halvings;
any unsupported input or arithmetic failure is BoundUnavailable. One extra
step beyond20 accommodates outward expansion at the inclusive power-of-two
limit. This is a work guard, not a claim of uniform bound tightness.

For any x in X, x/2^k belongs to X(k), including when one endpoint is subnormal:
BoundInterval multiplication expands a rounded result by an adjacent binary64
on each side. No assumption that scaling is always exact is required.

The existing Taylor evaluator uses sine degree81/cosine80. Including each next
zero Taylor coefficient gives Lagrange remainders bounded by B^83/83! and
B^82/82!, with B the absolute endpoint maximum. Every term, sum and remainder
uses outward arithmetic. Thus its returned S,C contain the true sine/cosine at
every phase in X(k).

Inductively, compute both of these from the previous pair:

```
nextS = 2*S*C
nextC = C.Square() - S.Square()
```

For every originally represented phase, sin(2y)=2sin(y)cos(y) and
cos(2y)=cos(y)^2-sin(y)^2 belong to those intervals. Outward operations preserve
inclusion. Correlated interval occurrences can make the result wider; they
cannot justify shrinking it. Intersection of each with [-1,1] preserves the true
trig values by an independent global range identity. A disjoint/inverted result
throws instead of yielding a bound. After k lifts the result encloses sin(x),
cos(x). No floating pi constant, native/libm trig value or sample maximum
participates in this upper-bound calculation.

The pre-existing SinCos [-8,8] contract stays intact. SinCosPhase delegates to
that path for existing inputs and uses scaling only outside the old range.
Only AffineTrimBounds circle coefficient evaluation calls the extended helper.
Actual B/90 endpoint evaluation already receives finite tight bounds; the
generic ScalarCurveBounds fallback is deliberately unchanged.

## Independent verification

[Anchor generator](../debug_output/environment/p11e-phase-anchors.py) evaluates
19 stored binary64 phases with Python Fraction arithmetic: direct sine
degree241/cosine240 and Lagrange remainders243/242. It uses no pi, native trig
or double-angle reconstruction. Exact rational interval endpoints are converted
outward to binary64 and frozen in [anchors](trig-phase-anchors.json). Tests
require production intervals to contain those narrow independent enclosures.

Cases include positive/negative phases, 0,subnormal endpoints,9.42477796076938,
12,16, +/-8 and their adjacent representable values. Interval tests require
interior extrema at3pi and9pi/2, broad[-32,32] coverage, underflow during scaling,
inclusive guard/adjacent values and explicit rejection beyond the guard. libm
values at the large guard are only sanity witnesses, not certification oracles.

The actual B/90 test separately requires trim, surface and3D-trims Verified for
all four regions, unchanged source/output fingerprints, no Failed metric and
an unresolved whole job. The coefficient bound therefore cannot silently
substitute for domain or endpoint correspondence. Final regression/evidence is
recorded separately in p11e-phase-verification.md.
