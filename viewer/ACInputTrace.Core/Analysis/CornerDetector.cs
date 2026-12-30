using ACInputTrace.Core.Model;

namespace ACInputTrace.Core.Analysis;

/// <summary>Two-pass curvature detection on a uniformly resampled AI corridor midpoint.</summary>
public sealed class CornerDetector(AnalysisOptions options)
{
    private sealed record Bend(int Start, int End, int Peak, double SignedAngle);
    private sealed record Gates(Bend Bend, double Entry, double Exit);

    public IReadOnlyList<TrackSection> Detect(TrackGeometry track)
    {
        var count = track.Points.Count;
        var spacing = track.LengthMeters / count;
        var points = Enumerable.Range(0, count).Select(index => track.AtProgress((double)index / count).Midpoint).ToArray();
        var baseline = Math.Clamp((int)Math.Round(options.CurvatureBaselineMeters / spacing), 1, Math.Max(1, count / 4));
        var radius = Math.Clamp((int)Math.Round(options.CurvatureSmoothingMeters / spacing), 1, Math.Max(1, count / 4));
        var curvature = new double[count];
        for (var index = 0; index < count; index++)
        {
            var before = points[index] - points[(index - baseline + count) % count];
            var after = points[(index + baseline) % count] - points[index];
            curvature[index] = Math.Atan2(before.Cross(after), before.Dot(after)) / (baseline * spacing);
        }

        var smoothed = new double[count];
        for (var index = 0; index < count; index++)
        {
            double sum = 0;
            for (var offset = -radius; offset <= radius; offset++)
                sum += curvature[(index + offset + count) % count];
            smoothed[index] = sum / (2 * radius + 1);
        }

        var primary = FindBends(smoothed, spacing, options.PrimaryCurvaturePerMeter, options.PrimaryMinimumAngleDegrees);
        var gates = new List<Gates>();
        for (var index = 0; index < primary.Count; index++)
        {
            var bend = primary[index];
            var previous = index > 0 ? (primary[index - 1].End + bend.Start) / 2.0 : 0;
            var next = index + 1 < primary.Count ? (bend.End + primary[index + 1].Start) / 2.0 : count - 1;
            gates.Add(new(bend, Math.Max(previous, bend.Start - options.EntryLeadMeters / spacing),
                Math.Min(next, bend.End + options.ExitRunoffMeters / spacing)));
        }

        foreach (var bend in FindBends(smoothed, spacing, options.ShallowCurvaturePerMeter, options.ShallowMinimumAngleDegrees))
        {
            if (primary.Any(other => bend.Start <= other.End && bend.End >= other.Start) ||
                gates.Any(gate => bend.Start < gate.Exit && bend.End > gate.Entry))
                continue;
            var left = gates.Where(gate => gate.Exit <= bend.Start).Select(gate => gate.Exit).DefaultIfEmpty(0).Max();
            var right = gates.Where(gate => gate.Entry >= bend.End).Select(gate => gate.Entry).DefaultIfEmpty(count - 1).Min();
            gates.Add(new(bend, Math.Max(left, bend.Start - options.EntryLeadMeters / spacing),
                Math.Min(right, bend.End + options.ExitRunoffMeters / spacing)));
        }

        return Array.AsReadOnly(gates.OrderBy(gate => gate.Bend.Peak)
            .Select((gate, index) => new TrackSection(index + 1, gate.Entry / count, gate.Exit / count,
                (double)gate.Bend.Peak / count, gate.Bend.SignedAngle)).Prepend(TrackSection.FullCircuit).ToArray());
    }

    private List<Bend> FindBends(double[] curvature, double spacing, double threshold, double minimumAngle)
    {
        var bends = new List<Bend>();
        var start = 0;
        var sign = 0;
        for (var index = 0; index <= curvature.Length; index++)
        {
            var nextSign = index < curvature.Length && Math.Abs(curvature[index]) >= threshold ? Math.Sign(curvature[index]) : 0;
            if (nextSign == sign) continue;
            if (sign != 0 && (index - start) * spacing >= options.MinimumBendLengthMeters)
            {
                var peak = start;
                double angle = 0;
                for (var sample = start; sample < index; sample++)
                {
                    angle += curvature[sample] * spacing;
                    if (Math.Abs(curvature[sample]) > Math.Abs(curvature[peak])) peak = sample;
                }
                var degrees = angle * 180 / Math.PI;
                if (Math.Abs(degrees) > minimumAngle) bends.Add(new(start, index - 1, peak, degrees));
            }
            start = index;
            sign = nextSign;
        }
        return bends;
    }
}
