namespace KodiakCleaner.Core.Tools.ResourceWatch;

/// <summary>What Resource Watch's chart draws.</summary>
public enum UsageMetric { Processor, Memory, DiskWrites, DiskReads, Gpu }

/// <summary>One bar of the chart: its start (UTC), its value in the metric's unit (percent or bytes) and a label for the tooltip.</summary>
public sealed record ChartPoint(DateTime Utc, double Value, string Label);

/// <summary>Buckets history rows into evenly spaced bars (empty bars where nothing was recorded).</summary>
public static class UsageChart
{
    public static List<ChartPoint> Build(IEnumerable<UsageRow> rows, DateTime fromUtc, DateTime toUtc, TimeSpan step, bool hourRows, UsageMetric metric)
    {
        var start = UsageAccumulator.Trim(fromUtc, step);
        int count = (int)Math.Ceiling((toUtc - start) / step);
        count = Math.Clamp(count, 1, 2000);
        var values = new double[count];
        double perBucketMinutes = step.TotalMinutes;
        foreach (var r in rows)
        {
            int i = (int)((r.Start - start) / step);
            if (i < 0 || i >= count) continue;
            switch (metric)
            {
                case UsageMetric.Processor: values[i] += hourRows ? r.Cpu * 60 / perBucketMinutes : r.Cpu / perBucketMinutes; break;
                case UsageMetric.Gpu: values[i] += hourRows ? r.Gpu * 60 / perBucketMinutes : r.Gpu / perBucketMinutes; break;
                case UsageMetric.Memory: values[i] = Math.Max(values[i], r.Memory); break;
                case UsageMetric.DiskWrites: values[i] += r.Writes; break;
                default: values[i] += r.Reads; break;
            }
        }
        var points = new List<ChartPoint>(count);
        for (int i = 0; i < count; i++)
        {
            var t = start + step * i;
            var local = t.ToLocalTime();
            string when = step >= TimeSpan.FromHours(1) ? local.ToString("ddd MMM d, h tt") : local.ToString("h:mm tt");
            string value = metric switch
            {
                UsageMetric.Processor or UsageMetric.Gpu => $"{values[i]:0.#}%",
                _ => Util.ByteSize.Format((long)values[i]),
            };
            points.Add(new ChartPoint(t, values[i], $"{when}: {value}"));
        }
        return points;
    }
}
