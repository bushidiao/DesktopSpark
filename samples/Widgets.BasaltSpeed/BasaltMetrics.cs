using System.Globalization;
using System.Text.Json;

namespace Widgets.BasaltSpeed;

/// <summary>Parsed outcome of a Basalt /metrics payload.</summary>
/// <param name="Current">Last non-zero sample of history.tok_s (0 when there is none).</param>
/// <param name="Average">Mean of the last <c>averageWindow</c> non-zero samples (0 when there is none).</param>
/// <param name="Sleeping">models[0].status.value == "sleeping".</param>
/// <param name="HasNonZero">Whether history.tok_s contained at least one non-zero sample.</param>
/// <param name="Prefill">Last non-null non-zero sample of history.prefill_tok_s_mean (0 when there is none).</param>
internal readonly record struct BasaltMetricsResult(double Current, double Average, bool Sleeping, bool HasNonZero, double Prefill);

/// <summary>
/// Pure parsing of the Basalt metrics JSON, kept free of network/UI code so it can be unit-tested.
/// Invalid JSON throws <see cref="JsonException"/>; missing/empty tok_s yields zero values without throwing.
/// </summary>
internal static class BasaltMetrics
{
    internal static BasaltMetricsResult Parse(string json, int averageWindow)
    {
        if (averageWindow < 1)
        {
            averageWindow = 1;
        }
        else if (averageWindow > 120)
        {
            averageWindow = 120;
        }

        using JsonDocument document = JsonDocument.Parse(json); // throws JsonException on invalid JSON
        JsonElement root = document.RootElement;

        double current = 0;
        double average = 0;
        bool hasNonZero = false;
        double prefill = 0;

        if (root.TryGetProperty("history", out JsonElement history))
        {
            if (history.TryGetProperty("tok_s", out JsonElement tokS) &&
                tokS.ValueKind == JsonValueKind.Array)
            {
                var nonZero = new List<double>();
                foreach (JsonElement item in tokS.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Number)
                    {
                        continue;
                    }

                    double sample = item.GetDouble();
                    if (sample != 0)
                    {
                        nonZero.Add(sample);
                        hasNonZero = true;
                        current = sample; // keep the last non-zero sample
                    }
                }

                if (nonZero.Count > 0)
                {
                    int take = Math.Min(averageWindow, nonZero.Count);
                    double sum = 0;
                    for (int i = nonZero.Count - take; i < nonZero.Count; i++)
                    {
                        sum += nonZero[i];
                    }

                    average = sum / take;
                }
            }

            // Prefill speed fallback: last non-null non-zero sample of prefill_tok_s_mean.
            if (history.TryGetProperty("prefill_tok_s_mean", out JsonElement prefillS) &&
                prefillS.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in prefillS.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Number)
                    {
                        continue;
                    }

                    double sample = item.GetDouble();
                    if (sample != 0)
                    {
                        prefill = sample;
                    }
                }
            }
        }

        bool sleeping = false;
        if (root.TryGetProperty("models", out JsonElement models) &&
            models.ValueKind == JsonValueKind.Array &&
            models.GetArrayLength() > 0 &&
            models[0].TryGetProperty("status", out JsonElement status) &&
            status.TryGetProperty("value", out JsonElement value) &&
            value.ValueKind == JsonValueKind.String)
        {
            sleeping = string.Equals(value.GetString(), "sleeping", StringComparison.OrdinalIgnoreCase);
        }

        return new BasaltMetricsResult(current, average, sleeping, hasNonZero, prefill);
    }

    /// <summary>Format a tok/s value: no decimals at >= 100, one decimal otherwise (invariant culture).</summary>
    internal static string FormatSpeed(double value)
    {
        return value >= 100
            ? value.ToString("0", CultureInfo.InvariantCulture)
            : value.ToString("0.0", CultureInfo.InvariantCulture);
    }
}