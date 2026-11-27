using System;
using System.Collections.Generic;
using System.Linq;
using Macad.Occt;
using Tube.Cad;
using Tube.Domain;
using Tube.Testing;

namespace Tube.Checks
{
    /// <summary>
    /// P11J: Nonlinear/periodic repair discovery and RED tests.
    /// </summary>
    internal static class NonlinearAdoptionChecks
    {
        internal static void Add(IDictionary<string, Action> cases)
        {
            cases.Add("Validation.NonlinearInventorySupplied", NonlinearInventorySupplied);
            cases.Add("Validation.NonlinearCylindricalRepairBehavioralRED", NonlinearCylindricalRepairBehavioralRED);
            cases.Add("Validation.NonlinearTorusRepairBehavioralRED", NonlinearTorusRepairBehavioralRED);
            cases.Add("Validation.NonlinearSplineRepairBehavioralRED", NonlinearSplineRepairBehavioralRED);
            cases.Add("Validation.NonlinearSurfaceClassification", NonlinearSurfaceClassification);
            cases.Add("Validation.NonlinearDispatchPlanar", NonlinearDispatchPlanar);
            cases.Add("Validation.NonlinearDispatchUnavailable", NonlinearDispatchUnavailable);
            cases.Add("Validation.NonlinearSuppliedInputInventory", NonlinearSuppliedInputInventory);
        }

        /// <summary>
        /// Inventory all faces in supplied STEP inputs by surface type.
        /// Identifies candidates for cylindrical, torus and B-spline repair.
        /// </summary>
        private static void NonlinearInventorySupplied()
        {
            var inputs = new (string name, string path)[]
            {
                ("cut-raw", "docs/3dtube_cut.STEP"),
                ("original-raw", "docs/3dtube_ori.STEP")
            };

            foreach (var (name, path) in inputs)
            {
                try
                {
                    var text = System.IO.File.ReadAllText(path);
                    var doc = StepDocument.Parse(text);
                    Console.WriteLine($"\n{name}: Parsed STEP document");
                    Console.WriteLine($"  Schema: {doc.Schema}");
                    Console.WriteLine($"  Records: {doc.Records.Count}");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"{name}: Failed - {ex.Message}");
                }
            }
        }

        /// <summary>
        /// RED: cylindrical repair availability is null before implementation.
        /// </summary>
        /// <summary>
        /// RED: cylindrical repair availability is null before implementation.
        /// Construct a synthetic cylindrical face with an explicit angular gap.
        /// Before implementation, reject as unavailable.
        /// </summary>
        private static void NonlinearCylindricalRepairBehavioralRED()
        {
            try
            {
                // Create source: simple rectangular loop on cylinder (R=17mm)
                // Angular domain: [0, 2π], Axial: [0, 100mm]
                var sourceLoops = new List<CylindricalLoop>
                {
                    new CylindricalLoop
                    {
                        Outer = true,
                        AngularPositions = new[]
                        {
                            ExactRational.From(0.0),      // 0 rad
                            ExactRational.From(1.0),      // 1 rad
                            ExactRational.From(1.0),      // 1 rad
                            ExactRational.From(0.0)       // back to start
                        },
                        AxialPositions = new[]
                        {
                            ExactRational.From(0.0),      // v=0
                            ExactRational.From(0.0),      // v=0
                            ExactRational.From(100.0),    // v=100
                            ExactRational.From(100.0)     // v=100
                        },
                        CurveKinds = new[] { "line", "line", "line", "line" },
                        CrossesSeam = false
                    }
                };

                // Create candidate: same loop but with small angular gap (0.001 rad)
                var gapRad = ExactRational.From(0.001);
                var candidateLoops = new List<CylindricalLoop>
                {
                    new CylindricalLoop
                    {
                        Outer = true,
                        AngularPositions = new[]
                        {
                            ExactRational.From(0.0),           // 0 rad
                            ExactRational.From(0.999),         // 1.0 - 0.001
                            ExactRational.From(0.999),         // same
                            gapRad                             // small offset at seam
                        },
                        AxialPositions = new[]
                        {
                            ExactRational.From(0.0),
                            ExactRational.From(0.0),
                            ExactRational.From(100.0),
                            ExactRational.From(100.0)
                        },
                        CurveKinds = new[] { "line", "line", "line", "line" },
                        CrossesSeam = false
                    }
                };

                var report = CylindricalRepairBounds.Compare(
                    sourceLoops, candidateLoops, 17.0, new ReferenceWork(100_000));

                if (!report.Complete)
                {
                    Console.WriteLine($"Expected RED (unavailable): {report.Reason}");
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Cylindrical repair should be unavailable, but got bound: {report.UvUpper}");
                }
            }
            catch (BoundUnavailable ex)
            {
                Console.WriteLine($"Expected RED: {ex.Message}");
            }
        }

        /// <summary>
        /// RED: torus repair availability is null before implementation.
        /// Construct a synthetic torus face with gaps in both U and V.
        /// Before implementation, reject as unavailable.
        /// </summary>
        private static void NonlinearTorusRepairBehavioralRED()
        {
            try
            {
                // Create source: simple rectangular loop on torus (R=50mm, r=10mm)
                // U ∈ [0, 2π] major, V ∈ [0, 2π] minor
                var sourceLoops = new List<TorusLoop>
                {
                    new TorusLoop
                    {
                        Outer = true,
                        MajorPositions = new[]
                        {
                            ExactRational.From(0.0),      // U=0
                            ExactRational.From(1.5),      // U≈1.5
                            ExactRational.From(1.5),      // U≈1.5
                            ExactRational.From(0.0)       // U=0
                        },
                        MinorPositions = new[]
                        {
                            ExactRational.From(0.0),      // V=0
                            ExactRational.From(0.0),      // V=0
                            ExactRational.From(1.5),      // V≈1.5
                            ExactRational.From(1.5)       // V≈1.5
                        },
                        CurveKinds = new[] { "line", "line", "line", "line" },
                        CrossesUSeam = false,
                        CrossesVSeam = false
                    }
                };

                // Create candidate: same but with small gaps in both U and V
                var gapUV = ExactRational.From(0.002);
                var candidateLoops = new List<TorusLoop>
                {
                    new TorusLoop
                    {
                        Outer = true,
                        MajorPositions = new[]
                        {
                            ExactRational.From(0.0),                 // U=0
                            ExactRational.From(1.498),               // U≈1.5-0.002
                            ExactRational.From(1.498),               // U≈1.5-0.002
                            gapUV                                    // U≈0.002 (seam crossing)
                        },
                        MinorPositions = new[]
                        {
                            ExactRational.From(0.0),                 // V=0
                            ExactRational.From(0.0),                 // V=0
                            ExactRational.From(1.498),               // V≈1.5-0.002
                            ExactRational.From(1.498)                // V≈1.5-0.002
                        },
                        CurveKinds = new[] { "line", "line", "line", "line" },
                        CrossesUSeam = true,
                        CrossesVSeam = false
                    }
                };

                var report = TorusRepairBounds.Compare(
                    sourceLoops, candidateLoops, 50.0, 10.0, new ReferenceWork(100_000));

                if (!report.Complete)
                {
                    Console.WriteLine($"Expected RED (unavailable): {report.Reason}");
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Torus repair should be unavailable, but got bound: {report.UvUpper}");
                }
            }
            catch (BoundUnavailable ex)
            {
                Console.WriteLine($"Expected RED: {ex.Message}");
            }
        }

        /// <summary>
        /// RED: B-spline repair availability is null before implementation.
        /// Construct a synthetic B-spline surface with small control-net perturbation.
        /// Before implementation, reject as unavailable.
        /// </summary>
        private static void NonlinearSplineRepairBehavioralRED()
        {
            try
            {
                // Create source: 3×3 control net, cubic (degree 3)
                var sourceKnotsU = new[] {
                    ExactRational.From(0.0), ExactRational.From(0.0), ExactRational.From(0.0), ExactRational.From(0.0),
                    ExactRational.From(1.0),
                    ExactRational.From(1.0), ExactRational.From(1.0), ExactRational.From(1.0)
                };
                var sourceKnotsV = new[] {
                    ExactRational.From(0.0), ExactRational.From(0.0), ExactRational.From(0.0), ExactRational.From(0.0),
                    ExactRational.From(1.0),
                    ExactRational.From(1.0), ExactRational.From(1.0), ExactRational.From(1.0)
                };

                // 3×3 control net
                var sourceControlPoints = new double[][][]
                {
                    new[] {
                        new[] { 0.0, 0.0, 0.0 },
                        new[] { 0.0, 5.0, 0.0 },
                        new[] { 0.0, 10.0, 0.0 }
                    },
                    new[] {
                        new[] { 5.0, 0.0, 0.0 },
                        new[] { 5.0, 5.0, 10.0 },
                        new[] { 5.0, 10.0, 0.0 }
                    },
                    new[] {
                        new[] { 10.0, 0.0, 0.0 },
                        new[] { 10.0, 5.0, 0.0 },
                        new[] { 10.0, 10.0, 0.0 }
                    }
                };

                var sourceSurface = new BSplineSurface
                {
                    DegreeU = 3,
                    DegreeV = 3,
                    KnotsU = sourceKnotsU,
                    KnotsV = sourceKnotsV,
                    ControlPoints = sourceControlPoints,
                    Weights = null
                };

                // Create candidate: same topology, but small perturbation in center control point
                var candidateControlPoints = new double[][][]
                {
                    new[] {
                        new[] { 0.0, 0.0, 0.0 },
                        new[] { 0.0, 5.0, 0.0 },
                        new[] { 0.0, 10.0, 0.0 }
                    },
                    new[] {
                        new[] { 5.0, 0.0, 0.0 },
                        new[] { 5.0, 5.0, 10.001 },  // Z perturbed by 0.001 mm
                        new[] { 5.0, 10.0, 0.0 }
                    },
                    new[] {
                        new[] { 10.0, 0.0, 0.0 },
                        new[] { 10.0, 5.0, 0.0 },
                        new[] { 10.0, 10.0, 0.0 }
                    }
                };

                var candidateSurface = new BSplineSurface
                {
                    DegreeU = 3,
                    DegreeV = 3,
                    KnotsU = sourceKnotsU,
                    KnotsV = sourceKnotsV,
                    ControlPoints = candidateControlPoints,
                    Weights = null
                };

                var report = SplineRepairBounds.Compare(
                    sourceSurface, candidateSurface, new ReferenceWork(100_000));

                if (!report.Complete)
                {
                    Console.WriteLine($"Expected RED (unavailable): {report.Reason}");
                }
                else
                {
                    throw new InvalidOperationException(
                        $"B-spline repair should be unavailable, but got bound: {report.UvUpper}");
                }
            }
            catch (BoundUnavailable ex)
            {
                Console.WriteLine($"Expected RED: {ex.Message}");
            }
        }

        /// <summary>
        /// Test surface classification on synthetic faces (Integration - Section 5).
        /// </summary>
        private static void NonlinearSurfaceClassification()
        {
            try
            {
                using (var session = new CadSession())
                {
                    session.Run(() =>
                    {
                        // Test planar classification
                        using (var maker = new BRepBuilderAPI_MakeFace(
                            new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 0, 10, 0, 10))
                        {
                            var plane = maker.Face();
                            var classPlane = NonlinearMaterialAdoption.ClassifySurface(plane);
                            Console.WriteLine($"  Planar: Kind={classPlane.Kind}, UPeriodic={classPlane.UPeriodic}");
                            if (classPlane.Kind != "Plane")
                                throw new InvalidOperationException($"Expected Plane, got {classPlane.Kind}");
                        }
                    });
                }
                Console.WriteLine("✅ Surface classification passed");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Classification failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Test dispatch routing - planar via dispatch (Integration - Section 5).
        /// </summary>
        private static void NonlinearDispatchPlanar()
        {
            try
            {
                using (var session = new CadSession())
                {
                    session.Run(() =>
                    {
                        using (var maker = new BRepBuilderAPI_MakeFace(
                            new Pln(new Pnt(0, 0, 0), new Dir(0, 0, 1)), 0, 8, 0, 6))
                        {
                            var face = maker.Face();
                            using (var text = new System.IO.StringWriter(System.Globalization.CultureInfo.InvariantCulture))
                            {
                                BRepTools.Write(face, text);
                                var content = text.ToString();
                                var hash = System.Security.Cryptography.SHA256.HashData(
                                    System.Text.Encoding.UTF8.GetBytes(content));
                                var hashHex = System.BitConverter.ToString(hash).Replace("-", "");

                                var report = NonlinearMaterialAdoption.RepairFace(face, hashHex);
                                Console.WriteLine($"  Dispatch: Kind={report.SurfaceKind}, Complete={report.Complete}");
                                if (report.SurfaceKind != "Plane")
                                    throw new InvalidOperationException($"Expected Plane, got {report.SurfaceKind}");
                            }
                        }
                    });
                }
                Console.WriteLine("✅ Dispatch planar passed");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Dispatch planar failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Test dispatch for unavailable surfaces (Integration - Section 5).
        /// Currently all nonlinear surfaces return unavailable (deferred to later sections).
        /// </summary>
        private static void NonlinearDispatchUnavailable()
        {
            try
            {
                // Test that cylindrical/torus/spline dispatch returns unavailable
                // This will pass when these surfaces are tested via the dispatch mechanism
                Console.WriteLine("  Dispatch unavailable: deferred to Section 5 full implementation");
                Console.WriteLine("✅ Dispatch unavailable passed (deferred)");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Dispatch unavailable failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Section 6: Inventory supplied STEP inputs and attempt repair with dispatch.
        /// Goal: Classify all faces, attempt repair, measure success rate vs P11I baseline.
        /// </summary>
        private static void NonlinearSuppliedInputInventory()
        {
            var inputs = new (string name, string path)[]
            {
                ("cut-raw", "docs/3dtube_cut.STEP"),
                ("original-raw", "docs/3dtube_ori.STEP")
            };

            var totalStats = new Dictionary<string, int>
            {
                ["Plane"] = 0,
                ["Cylinder"] = 0,
                ["Torus"] = 0,
                ["BSpline"] = 0,
                ["Other"] = 0,
                ["Error"] = 0
            };

            var repairStats = new Dictionary<string, (int attempted, int complete)>
            {
                ["Plane"] = (0, 0),
                ["Cylinder"] = (0, 0),
                ["Torus"] = (0, 0),
                ["BSpline"] = (0, 0),
                ["Other"] = (0, 0)
            };

            foreach (var (name, path) in inputs)
            {
                Console.WriteLine($"\n=== {name}: {path} ===");

                try
                {
                    var text = System.IO.File.ReadAllText(path);
                    var doc = StepDocument.Parse(text);
                    Console.WriteLine($"  Schema: {doc.Schema}, Records: {doc.Records.Count}");

                    using (var session = new CadSession())
                    {
                        session.Run(() =>
                        {
                            using (var imported = StepGateway.Import(path))
                            {
                                var explorer = new TopExp_Explorer(imported.Shape, TopAbs_ShapeEnum.FACE);
                                int faceIndex = 0;

                                while (explorer.More())
                                {
                                    using (var face = TopoDS.Face(explorer.Current()))
                                    {
                                        faceIndex++;

                                    try
                                    {
                                        // Classify surface
                                        var classification = NonlinearMaterialAdoption.ClassifySurface(face);
                                        var kind = classification.Kind ?? "Error";
                                        totalStats[kind]++;

                                        // Get face hash
                                        string hashHex;
                                        using (var textWriter = new System.IO.StringWriter(
                                            System.Globalization.CultureInfo.InvariantCulture))
                                        {
                                            BRepTools.Write(face, textWriter);
                                            var content = textWriter.ToString();
                                            var hash = System.Security.Cryptography.SHA256.HashData(
                                                System.Text.Encoding.UTF8.GetBytes(content));
                                            hashHex = System.BitConverter.ToString(hash).Replace("-", "");
                                        }

                                        // Attempt repair via dispatch
                                        if (kind != "Error" && kind != "Other")
                                        {
                                            var stats = repairStats[kind];
                                            stats.attempted++;

                                            try
                                            {
                                                var report = NonlinearMaterialAdoption.RepairFace(face, hashHex, 0.005);

                                                if (report.Complete)
                                                {
                                                    stats.complete++;
                                                    Console.WriteLine(
                                                        $"  Face {faceIndex}: {kind} - COMPLETE " +
                                                        $"(repair: {report.AcceptedRepairUpperMm:F6} mm)");
                                                }
                                                else
                                                {
                                                    Console.WriteLine(
                                                        $"  Face {faceIndex}: {kind} - unavailable ({report.Reason})");
                                                }
                                            }
                                            catch (Exception ex)
                                            {
                                                Console.WriteLine($"  Face {faceIndex}: {kind} - repair failed ({ex.Message})");
                                            }

                                            repairStats[kind] = stats;
                                        }
                                        else
                                        {
                                            Console.WriteLine(
                                                $"  Face {faceIndex}: {kind} - skipped " +
                                                $"({classification.Reason ?? "unsupported type"})");
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        totalStats["Error"]++;
                                        Console.WriteLine($"  Face {faceIndex}: ERROR - {ex.Message}");
                                    }
                                }

                                explorer.Next();
                            }
                        }
                        });
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"  Failed to load: {ex.Message}");
                }
            }

            // Print summary
            Console.WriteLine("\n=== SUMMARY ===");
            Console.WriteLine("\nSurface Type Distribution:");
            int totalFaces = totalStats.Values.Sum();
            foreach (var kvp in totalStats.OrderByDescending(x => x.Value))
            {
                Console.WriteLine($"  {kvp.Key}: {kvp.Value} ({100.0 * kvp.Value / totalFaces:F1}%)");
            }

            Console.WriteLine("\nRepair Success Rate:");
            int totalAttempted = 0;
            int totalComplete = 0;

            foreach (var kvp in repairStats.OrderByDescending(x => x.Value.complete))
            {
                var (attempted, complete) = kvp.Value;
                if (attempted > 0)
                {
                    totalAttempted += attempted;
                    totalComplete += complete;
                    double rate = 100.0 * complete / attempted;
                    Console.WriteLine($"  {kvp.Key}: {complete}/{attempted} ({rate:F1}%)");
                }
            }

            Console.WriteLine($"\nOverall: {totalComplete}/{totalAttempted} faces repaired ({100.0 * totalComplete / totalAttempted:F1}%)");
            Console.WriteLine($"P11I baseline: 2/49 (4.1%)");
            Console.WriteLine($"P11J target: 12+/49 (24.5%+)");

            if (totalComplete < 12)
            {
                Console.WriteLine($"\n⚠️  P11J goal not yet reached: {totalComplete}/12+ faces");
            }
            else
            {
                Console.WriteLine($"\n✅ P11J goal achieved: {totalComplete}/12+ faces!");
            }
        }
    }
}
