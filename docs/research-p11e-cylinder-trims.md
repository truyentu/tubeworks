# P11E exact cylindrical restrictions and remaining material defects

Date: 2026-11-17, Asia/Bangkok. Stack: Macad4.4.2193 / OCCT7.9.1. This document
describes an exact correspondence extension, not a whole-job tolerance certificate.

## What the supplied cut actually does

The fresh read-only survey is
`debug_output/p11e-cylinder-survey/cut-trims-bases.json`; it uses the completed
planar transport pipeline and both existing exact matchers. All 26 unresolved
A/0 trim comparisons are cylindrical. Sewing can turn a four-edge cylindrical
wire into a nine- or twelve-edge wire. New boundary pcurves can be trimmed lines
with different origins, signs, parameter intervals and edge orientations.

An independent Python `Fraction` survey computes exact-real line equations and
coordinate endpoints from stored binary64 values, rather than using rounded
endpoint evaluations. `classify.py` and `exact-affine-classification.json` retain
the procedure/results. Every one of the 26 comparisons contains an exact line
coverage defect. This is discovery data, not a complete face certificate: it
does not prove nonline/spline correspondence, nesting or full 3D boundary bounds.

Examples:

- piece-1/final-17/assembly: the last native restriction extends the same line
  by exactly 3.3306690738754696e-15 in U. Other edges are exactly reparameterized.
- piece-1/final-18/assembly: uncovered/duplicated U cells have widths around
  8.326672684688674e-17 and 1.249000902703301e-16.
- piece-2/final-20/assembly: corresponding non-axis UV lines have different
  exact intercepts despite small residuals. They are not one identical base.
- piece-4/final-3/assembly and piece-6/final-39/assembly: different line origins,
  reversed native parameter direction and small endpoint gaps/overlaps coexist.

Some widths reported as order1 by the classification are unmatched intervals on
two distinct nearly parallel line equations; they are not order1mm physical
deviations. Likewise a small UV width is not itself a full material-domain bound.

## Exact change of parameter

For an axis-aligned UV line, use its variable coordinate as the common parameter:

    q = o + s*t,    t = s*(q-o),    s in {-1,+1}.

Its constant UV coordinate must match exactly. Multiply native edge traversal
orientation by s to compare effective traversal. Both complete wires must have
the same outer/inner role and orientation and unique loop counterparts. All
coordinate interval endpoints are computed with exact signed dyadic integers.
Partition at every endpoint; every occupied open cell must contain exactly one
source and one target restriction with the same effective orientation. Retain
closed endpoints. Gaps, overlaps, duplicate coverage or unmatched bases reject.

Unchanged non-axis curves retain the existing exact-base/shared-parameter rule,
including every B-spline coefficient, knot, multiplicity and weight. A trimmed
wrapper is removed only after checking that its actual stored edge range is
contained. Generated projections still require the existing exact audit.

This proves equality of oriented UV traces in the **same chart**, under the
existing valid-face/loop-domain preconditions. It is not a perturbation argument.
In particular, U=0 and a stored approximation of2*pi stay distinct chart edges;
there is no modulo reduction, approximate seam pairing or missing-hole fallback.
General oblique-line reparameterization, periodic chart transitions and rounded
nonidentical domains remain unsupported unless an earlier exact matcher applies.

## Independent continuous 3D bounds

Exact UV correspondence does not imply equality of the stored 3D boundary. For
each axis-line span, native 3D and pcurve ranges must agree; both native locations
must be identity. Native 3D wrappers must contain the whole represented range.

For a 3D line C(t)=P+D*t, substituting t=s*(q-o) gives

    C(q) = (P-s*D*o) + (s*D)*q.

Bound transformed constant and linear coefficient differences using outward
interval arithmetic over the complete common q interval. For a circle
C(t)=P+r*X*cos(t)+r*Y*sin(t), put delta=-s*o. The common-coordinate coefficients are

    cosine = r*(X*cos(delta)+Y*sin(delta))
    sine   = s*r*(-X*sin(delta)+Y*cos(delta)).

The sum of transformed center/cosine/sine difference norms bounds all q because
abs(sin(q)),abs(cos(q))<=1. The existing interval Taylor trig routine supplies
sin/cos(delta); its audited argument range remains [-8,8]. Large unaudited
argument reduction fails closed. Other reparameterized 3D curve families remain
unsupported; unchanged non-axis spans reuse the prior continuous span bounds.

Each whole-edge endpoint, including a new interior split vertex, is compared
against the opposite curve evaluated at the **mapped** parameter. Both directions
are mandatory. Every stored vertex occurrence must be accounted for; internal
or unexplained vertices reject. UV identity cannot hide displaced supports,
curves or vertices. Only bound calculations use outward floating intervals;
correspondence decisions never use those rounded intervals.

## Sources and limits

- Notebook b9438774-8fa9-4a93-8d0b-99a18ee704db was queried before design:
  "For exact CAD B-rep trimmed cylindrical face correspondence after rigid
  unbend/fuse: which indexed primary sources prove material-domain equivalence
  under affine pcurve reparameterization and periodic seams?" Conversation:
  10dc5f93-70e6-43b2-bb61-03156fe9ae0a. The response explicitly reports no indexed
  primary theorem/citations for general periodic/toleranced domain equivalence.
  Its generated topological assertions are not used as mathematical evidence.
- Pinned `debug_output/environment/official-sources/Macad-release-Geom2d.h`
  documents P(U)=O+U*Dir for Geom2d_Line, reversal, trimmed copies, BasisCurve and
  actual wrapper domains. Local OCCT7.9.1 headers provide matching semantics.
- The proof above is an elementary substitution and exact interval-coverage
  argument. It does not rely on a guessed native API or an external general
  homotopy theorem.

Comparator method changes to `p11-representation-5`. No source STEP, working
tolerance, normalization operation, unbend representation, sewing or publication
policy changes. Full P11E remains Partial until the remaining nonidentical
material domains are bounded. The 33 normalization domains, full source reference
and sequential error budget remain separate obligations before P12.

## Supplemental primary-source search during final regression

NotebookLM fast web research task `ef332254-9cf7-4298-af22-721ea6471b2c` returned
10 candidates. Only relevant primary papers were selected; two were successfully
imported into the same project notebook. The raw indexed text was then retrieved
and inspected directly, rather than accepting the generated search descriptions.
Start/status/import and both raw source records are preserved under
`debug_output/environment/p11e-cylinder-*.json`.

1. YunFan Zhou, Daniel Zint, Nafiseh Izadyar, Michael Tao, Daniele Panozzo and
   Teseo Schneider, [Topology-First B-Rep Meshing](https://arxiv.org/html/2604.02141v1),
   arXiv:2604.02141v1, 2 April 2026. Notebook source
   `17af93fb-c82f-4e50-a93c-0d1d498231ef`.
   Section2 directly discusses the same issue: a logical B-rep edge can have
   mutually inconsistent3Dand multiple UV representations, with small gaps,
   overlaps and mismatched endpoints. The algorithm reconstructs mesh loops from
   the3Dtopology instead of relying on inconsistent UV trims. It is useful as a
   topology-first reference architecture, but **not a geometric certificate**:
   Section4.2 estimates surface error using order5quadrature samples and Section6
   explicitly states it offers best-effort geometry without formal geometric
   guarantees. Dense correspondence of patch interiors is also listed as future
   work. Therefore its tolerance parameter cannot become this project's0.05mm
   upper bound, and its mesh output cannot replace an AP203 solid.
2. Sergio Cabello, Yuanxin Liu, Andrea Mantler and Jack Snoeyink,
   [Testing Homotopy for Paths in the Plane](https://graphics.stanford.edu/courses/cs468-02-fall/readings/homotopy.pdf),
   SoCG2002. Notebook source `8deab2b6-bc80-47df-9c23-0c0b62e98488`.
   The input consists of polygonal paths with the same endpoints and point
   obstacles; the paper tests whether their concatenated loop is contractible.
   This supplies a concrete topological condition, but no Hausdorff/material
   displacement bound, toleranced endpoint semantics, NURBS enclosure or periodic
   cylinder-chart transition. Its hypotheses are not established by a small
   pcurve residual on the actual supplied B-rep.

The search also suggested a pcurve-intersection optimization paper, but no usable
indexed primary text was returned by this import. It is a lead, not relied-on
evidence. No new dependency or heuristic geometry acceptance was added.

The next genuine acceptance extension needs an explicit bounded relation between
the toleranced3Dedge/vertex graph, regularized closed trim domains and both face
interiors, including holes and seams. It must account for repair displacement
and compose that cost with support/transport errors. Exact affine matching alone
cannot resolve the nonzero cells demonstrated by the supplied fixture.

## Candidate for the next actual-data extension: bounded interface collars

The current discovery examples suggest a narrower route than a general NURBS
homotopy matcher: many changed UV restrictions are near the axial ends of sewn
carrier faces, while feature curves remain unchanged. This is a hypothesis to
verify on every actual pair, not an accepted bound or a claim that all features
are already separated from those ends.

For genuinely closed oriented cycles, if their difference is a sum of closed
cycles supported inside bounded convex collars K_i, their winding numbers agree
outside those collars. Thus any material difference is localized to the collars.
This alone does **not** supply a useful Hausdorff bound: a collar can span half
or all the circumference. A full proof also needs a nearby point in the common
material for every possible differing point, with metric conversion through the
actual cylindrical supports. Collar axial width alone is insufficient.

Before implementing that route, establish all of these obligations:

1. Identify every changed and unchanged restriction through actual face/edge
   history and exact coefficient/range coverage. Enclose the complete changed
   traces, not only their endpoints. Check the unchanged cutout curves are
   separated from each candidate collar.
2. Specify the reference semantics of toleranced endpoint gaps. Construct and
   bound all required closing paths at the logical vertices; show their costs
   and that the *difference* cycles close inside the declared collars. Native
   BRepCheck validity or a small gap does not establish this automatically.
3. Prove the two material domains agree outside the collars, including loop
   roles, holes, seam occurrences and periodic chart lifting. A single sampled
   inside point or equal genus/volume is insufficient.
4. Construct a common-material witness map for the complete collar regions, so
   their axial/angular displacements and support differences yield a continuous
   two-way3Dupper. Include its repair/reference cost in the sequential budget.

If any obligation is missing, retain Unverified/null. This candidate avoids
requiring a general perturbation theorem, but it still requires a precise
reference and complete coverage proof. No part of it is enabled by method5.
