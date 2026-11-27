# Project debugging patterns

## A new face can still share mutable support geometry

P11I, 2026-11-18: `BRep_Builder.MakeFace` with the original `Geom_Plane` handle
created a distinct face while sharing its mutable support. Translating the
candidate plane changed the source fingerprint. Clone the plane, require a
distinct handle and exact coefficients, and test candidate-support mutation.
Distinct TopoDS identity does not establish independent geometry ownership.

## Text BRep hashes do not bind every native binary64 value

P11I, 2026-11-18: the text writer rounded actual vertex coordinates and scalar
ranges. A one-ULP vertex mutation left the text SHA unchanged. A local finite
adoption proof must additionally bind the full native support/curve/pcurve/range/
vertex/tolerance data it uses. The planar slice stores explicit binary64 binding
bytes, includes their SHA in reference identities and rechecks both exact hashes
before reuse. Keep rounded BRep artifacts for topology/independent curve readback;
do not parse their vertex text as exact native values. This is not a general
binary binding for nonlinear/periodic native geometry.

## Restored source timestamp can make an incremental build test the wrong code

Observed during P11G residual-reference RED/GREEN, 2026-11-17. Copy-Item restored
a source file together with its old LastWriteTime. The compiled RED DLL was newer,
so MSBuild skipped compiling the restored source. A subsequent run still used
the RED implementation despite the source text containing the proposed fix.

After restoring source, update its LastWriteTime or explicitly rebuild the
affected project, then verify the actual product/test/probe DLL hashes. Freeze
sources before build and binaries before tests. Do not use a successful build
exit alone as proof that restored code was compiled. Preserve failed runs and
only count the genuinely rebuilt GREEN as evidence.

Do not build a native test output while an owned test executable still has its
DLLs loaded. Run build and test stages sequentially; inspect the active process
and completed report before starting the next build.

## Borrowing a caller's `TopoDS_Shape` into an `IDisposable` result causes C++ double-free (`0xC0000005`)

P12/P16, 2026-11-24: `TorusNativeAdoption.Adopt` and `CylindricalNativeExact.AdoptNativeExact`
assigned `result.Shape = source` directly and called `Shape?.Dispose()` inside `Dispose()`.
Because `Macad.Occt` `Dispose()` `delete`s the wrapper's raw C++ `::TopoDS_Face*`, disposing
`using var result = Adopt(source, ...)` freed the caller's `source` instance prematurely,
triggering `0xC0000005` (`AccessViolationException`) in subsequent `TopoDS_Builder.Add` or
`BRepCheck_Analyzer` calls. Always allocate an independent C++ `TopoDS_Face` wrapper via
`source.ToFace()` when storing a face reference inside an `IDisposable` result container.
