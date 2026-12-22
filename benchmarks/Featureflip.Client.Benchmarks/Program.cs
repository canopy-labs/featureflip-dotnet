// In-process flag-evaluation microbenchmark (identical spec across the Featureflip server SDKs).
// Measures ONLY FlagEvaluator.Evaluate for one flag against one context: no network, no store
// lookup, no event queue. The five `bench-*` flagVectors from the golden fixture are the scenarios.
//
// Run from packages/csharp-sdk:
//   dotnet run -c Release --project benchmarks/Featureflip.Client.Benchmarks
// Env: FEATUREFLIP_BENCH_WARMUP (default 100000), FEATUREFLIP_BENCH_ITERATIONS (default 200000).
// stdout: one compact JSON line per scenario. Everything else goes to stderr.

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Featureflip.Client;
using Featureflip.Client.Internal;
using Featureflip.Client.Internal.Models;

// Matches Internal/FeatureFlagHttpClient.cs deserialization options (and GoldenVectorTests).
var wire = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Converters = { new JsonStringEnumConverter(namingPolicy: null) }
};

static object? ToClr(JsonElement e) => e.ValueKind switch
{
    JsonValueKind.Number => e.GetDouble(),
    JsonValueKind.True or JsonValueKind.False => e.GetBoolean(),
    JsonValueKind.Array => e.EnumerateArray().Select(ToClr).ToList(),
    JsonValueKind.Object => e.EnumerateObject().ToDictionary(p => p.Name, p => ToClr(p.Value)),
    _ => e.GetString(),
};

static int EnvInt(string name, int fallback) =>
    int.TryParse(Environment.GetEnvironmentVariable(name), out var n) && n > 0 ? n : fallback;

var warmup = EnvInt("FEATUREFLIP_BENCH_WARMUP", 100_000);
var iterations = EnvInt("FEATUREFLIP_BENCH_ITERATIONS", 200_000);
var runtime = RuntimeInformation.FrameworkDescription;

using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "vectors.json")));
var vectors = doc.RootElement.GetProperty("flagVectors").EnumerateArray()
    .Where(v => v.GetProperty("id").GetString()!.StartsWith("bench-", StringComparison.Ordinal))
    .ToList();
if (vectors.Count == 0)
{
    Console.Error.WriteLine("no bench-* flagVectors in fixture");
    return 1;
}

var evaluator = new FlagEvaluator();
long sink = 0;

foreach (var v in vectors)
{
    var id = v.GetProperty("id").GetString()!;
    var flags = v.GetProperty("flags").EnumerateArray().Select(f => f.Deserialize<FlagConfiguration>(wire)!).ToList();
    var segmentDict = v.GetProperty("segments").EnumerateArray()
        .Select(s => s.Deserialize<Segment>(wire)!)
        .ToDictionary(s => s.Key, StringComparer.Ordinal);
    var allFlags = flags.ToDictionary(f => f.Key, StringComparer.Ordinal);

    var ctxEl = v.GetProperty("context");
    var ctx = new EvaluationContext
    {
        UserId = ctxEl.TryGetProperty("userId", out var u) ? u.GetString() : null
    };
    if (ctxEl.TryGetProperty("attributes", out var attrs))
    {
        foreach (var a in attrs.EnumerateObject())
        {
            ctx.Set(a.Name, ToClr(a.Value)!);
        }
    }

    var flag = allFlags[v.GetProperty("flagKey").GetString()!];
    Func<string, Segment?> getSegment = k => segmentDict.GetValueOrDefault(k);

    // Correctness gate.
    var expected = v.GetProperty("expected");
    var er = expected.GetProperty("reason");
    var first = evaluator.Evaluate(flag, ctx, allFlags: allFlags, getSegment: getSegment);
    var wantVariation = expected.GetProperty("variation").GetString();
    var wantKind = er.GetProperty("kind").GetString();
    var wantRule = er.TryGetProperty("ruleId", out var rid) ? rid.GetString() : null;
    if (first.VariationKey != wantVariation
        || first.Reason.ToString() != wantKind
        || (wantRule is not null && first.RuleId != wantRule))
    {
        Console.Error.WriteLine(
            $"MISMATCH {id}: got variation={first.VariationKey} reason={first.Reason} ruleId={first.RuleId}; " +
            $"expected variation={wantVariation} reason={wantKind} ruleId={wantRule}");
        return 1;
    }

    for (var i = 0; i < warmup; i++)
    {
        var r = evaluator.Evaluate(flag, ctx, allFlags: allFlags, getSegment: getSegment);
        sink += r.VariationKey?.Length ?? 0;
    }

    var durations = new long[iterations];
    var nsPerTick = 1_000_000_000.0 / Stopwatch.Frequency;
    for (var i = 0; i < iterations; i++)
    {
        var t0 = Stopwatch.GetTimestamp();
        var r = evaluator.Evaluate(flag, ctx, allFlags: allFlags, getSegment: getSegment);
        var t1 = Stopwatch.GetTimestamp();
        durations[i] = (long)((t1 - t0) * nsPerTick);
        sink += r.VariationKey?.Length ?? 0;
    }

    Array.Sort(durations);
    long sum = 0;
    foreach (var d in durations) sum += d;
    long Nearest(double p) => durations[(int)Math.Ceiling(p * iterations) - 1];
    var mean = (long)Math.Round((double)sum / iterations, MidpointRounding.AwayFromZero);

    Console.WriteLine(
        $"{{\"featureflipBench\":1,\"sdk\":\"dotnet\",\"scenario\":{JsonSerializer.Serialize(id)}," +
        $"\"warmup\":{warmup},\"iterations\":{iterations},\"p50Ns\":{Nearest(0.50)},\"p99Ns\":{Nearest(0.99)}," +
        $"\"meanNs\":{mean},\"runtime\":{JsonSerializer.Serialize(runtime)}}}");
}

Console.Error.WriteLine($"sink={sink}");
return 0;
