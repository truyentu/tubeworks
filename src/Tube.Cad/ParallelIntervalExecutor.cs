using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;

namespace Tube.Cad
{
    /// <summary>
    /// Deterministic bounded-concurrency executor for pure-managed interval/rational evaluations.
    /// Never invoke OCCT / C++/CLI handles inside parallel delegates; extract immutable snapshots in Phase 1 first.
    /// </summary>
    internal static class ParallelIntervalExecutor
    {
        internal const int HardThreadCap = 4;

        private static readonly AsyncLocal<int?> DegreeOverride = new AsyncLocal<int?>();

        internal static int DefaultMaxDegreeOfParallelism =>
            Math.Min(HardThreadCap, Math.Max(1, Environment.ProcessorCount));

        internal static int ResolveDegreeOfParallelism(int? explicitMaxDegree = null)
        {
            if (explicitMaxDegree.HasValue)
            {
                if (explicitMaxDegree.Value < 1 || explicitMaxDegree.Value > 64)
                    throw new ArgumentOutOfRangeException(nameof(explicitMaxDegree));
                return explicitMaxDegree.Value;
            }

            var overridden = DegreeOverride.Value;
            if (overridden.HasValue)
                return overridden.Value;

            return DefaultMaxDegreeOfParallelism;
        }

        internal static void WithDegreeOfParallelism(int maxDegreeOfParallelism, Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            WithDegreeOfParallelism(maxDegreeOfParallelism, () =>
            {
                action();
                return 0;
            });
        }

        internal static T WithDegreeOfParallelism<T>(int maxDegreeOfParallelism, Func<T> action)
        {
            if (maxDegreeOfParallelism < 1 || maxDegreeOfParallelism > 64)
                throw new ArgumentOutOfRangeException(nameof(maxDegreeOfParallelism));
            if (action == null)
                throw new ArgumentNullException(nameof(action));

            int? previous = DegreeOverride.Value;
            DegreeOverride.Value = maxDegreeOfParallelism;
            try
            {
                return action();
            }
            finally
            {
                DegreeOverride.Value = previous;
            }
        }

        internal static TResult[] Execute<TItem, TResult>(
            IReadOnlyList<TItem> items,
            Func<TItem, int, CancellationToken, TResult> body,
            CancellationToken cancellation = default,
            int? maxDegreeOfParallelism = null)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (body == null) throw new ArgumentNullException(nameof(body));
            return Execute(items.Count, (i, ct) => body(items[i], i, ct), cancellation, maxDegreeOfParallelism);
        }

        internal static TResult[] Execute<TResult>(
            int count,
            Func<int, CancellationToken, TResult> body,
            CancellationToken cancellation = default,
            int? maxDegreeOfParallelism = null)
        {
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            if (body == null) throw new ArgumentNullException(nameof(body));
            cancellation.ThrowIfCancellationRequested();
            if (count == 0) return Array.Empty<TResult>();

            int dop = ResolveDegreeOfParallelism(maxDegreeOfParallelism);
            var results = new TResult[count];

            if (dop == 1 || count == 1)
            {
                for (int i = 0; i < count; i++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    results[i] = body(i, cancellation);
                }
                return results;
            }

            int workerCount = Math.Min(dop, count);
            var errors = new Exception[count];
            int nextIndex = -1;
            int stopAtIndex = count;
            int cancelObserved = 0;

            // Spawn exactly workerCount bounded workers and claim indices monotonically (0, 1, 2, ...).
            // When any index k fails with a domain exception, stopAtIndex is tightened to min(stopAtIndex, k):
            // every index j < k was already claimed by an active worker and runs to completion before Parallel.For returns,
            // guaranteeing deterministic rethrow of the smallest failing index just like sequential execution.
            Parallel.For(0, workerCount, new ParallelOptions { MaxDegreeOfParallelism = workerCount }, _ =>
            {
                while (true)
                {
                    if (cancellation.IsCancellationRequested || Volatile.Read(ref cancelObserved) != 0)
                        break;

                    int i = Interlocked.Increment(ref nextIndex);
                    if (i >= Volatile.Read(ref stopAtIndex))
                        break;

                    try
                    {
                        results[i] = body(i, cancellation);
                    }
                    catch (OperationCanceledException oce) when (cancellation.IsCancellationRequested)
                    {
                        errors[i] = oce;
                        Volatile.Write(ref cancelObserved, 1);
                        break;
                    }
                    catch (Exception ex)
                    {
                        errors[i] = ex;
                        int prev;
                        do
                        {
                            prev = Volatile.Read(ref stopAtIndex);
                            if (i >= prev) break;
                        } while (Interlocked.CompareExchange(ref stopAtIndex, i, prev) != prev);
                    }
                }
            });

            if (cancellation.IsCancellationRequested)
                cancellation.ThrowIfCancellationRequested();

            for (int i = 0; i < count; i++)
            {
                if (errors[i] != null)
                    ExceptionDispatchInfo.Capture(errors[i]).Throw();
            }

            return results;
        }
    }
}
