using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Engine.Random;

namespace QueueSimulator.Engine.Analysis;

/// <summary>Classical Pearson chi-square GOF with explicit expected-count pooling and honest calibration limits.</summary>
public sealed class GoodnessOfFitService(IDistributionCdfService cdf) : IGoodnessOfFitService
{
    private const double ProbabilityTolerance = 1e-9;
    private readonly IDistributionCdfService _cdf = cdf ?? throw new ArgumentNullException(nameof(cdf));

    public GoodnessOfFitTestResult Test(GoodnessOfFitTestRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        if (request.Distribution.Type is GoodnessOfFitDistributionType.Deterministic or GoodnessOfFitDistributionType.Empirical)
        {
            int unavailableN = request.InputMode == GoodnessOfFitInputMode.ObservedFrequencyTable
                ? checked((int)request.FrequencyBins.Sum(bin => bin.ObservedFrequency)) : request.Observations.Count;
            return new GoodnessOfFitTestResult(unavailableN, request.Distribution, request.SignificanceLevel,
                double.NaN, null, null, null, null, GoodnessOfFitValidity.NotApplicable,
                "Classical chi-square goodness-of-fit testing is not applicable to this reference distribution.",
                "No calibrated classical Pearson chi-square procedure is implemented for deterministic or empirical references.",
                BuildWarnings(request, request.InputMode == GoodnessOfFitInputMode.ObservedFrequencyTable).AsReadOnly(), []);
        }
        if (request.ParameterMode == GoodnessOfFitParameterMode.EstimatedFromSample &&
            request.InputMode == GoodnessOfFitInputMode.ObservedFrequencyTable)
        {
            long total = request.FrequencyBins.Sum(bin => bin.ObservedFrequency);
            if (total <= 0 || request.FrequencyBins.Any(bin => bin.ObservedFrequency < 0))
                throw new ArgumentException("Grouped frequencies must be non-negative and have a positive total.", nameof(request));
            List<string> warnings = BuildWarnings(request, grouped: true);
            warnings.Add("Parameter fitting from grouped frequencies is unavailable because the likelihood and calibration procedure for this family/binning scheme is not implemented.");
            return new GoodnessOfFitTestResult(checked((int)total), request.Distribution, request.SignificanceLevel,
                double.NaN, null, null, null, null, GoodnessOfFitValidity.InferenceUnavailable,
                "Inference unavailable: parameters cannot be fitted and calibrated from this grouped frequency table.",
                "Grouped-data parameter estimation and bootstrap calibration are not implemented.", warnings.AsReadOnly(), []);
        }
        double[] observations = request.InputMode == GoodnessOfFitInputMode.IndependentlyGenerated
            ? GenerateIndependentSample(request.Distribution, request.GeneratedSampleSize, request.RandomSeed).ToArray()
            : request.Observations.ToArray();
        bool fromFrequencyTable = request.InputMode == GoodnessOfFitInputMode.ObservedFrequencyTable;
        if (fromFrequencyTable && observations.Length != 0)
            throw new ArgumentException("Frequency-table mode must not also provide raw observations.", nameof(request));
        if (!fromFrequencyTable && observations.Length == 0)
            throw new ArgumentException("At least one observation is required.", nameof(request));
        if (observations.Any(value => !double.IsFinite(value)))
            throw new ArgumentException("Observations must all be finite; none are discarded.", nameof(request));

        GoodnessOfFitDistribution distribution = request.ParameterMode == GoodnessOfFitParameterMode.EstimatedFromSample
            ? FitDistribution(request.Distribution, observations, fromFrequencyTable)
            : request.Distribution;
        int sampleSize = fromFrequencyTable
            ? checked((int)request.FrequencyBins.Sum(bin => bin.ObservedFrequency))
            : observations.Length;
        if (sampleSize <= 0) throw new ArgumentException("Total observed frequency must be positive.", nameof(request));

        List<WorkingBin> original = fromFrequencyTable
            ? BuildFrequencyBins(request.FrequencyBins, distribution)
            : BuildRawBins(request, distribution, observations);
        long observedTotal = original.Sum(bin => bin.Observed);
        if (observedTotal != sampleSize)
            throw new ArgumentException($"Observed frequencies sum to {observedTotal}, but sample size is {sampleSize}.", nameof(request));
        double probabilityTotal = original.Sum(bin => bin.Probability);
        if (Math.Abs(probabilityTotal - 1) > ProbabilityTolerance)
            throw new ArgumentException($"Theoretical bin probabilities sum to {probabilityTotal:G17}, not one.", nameof(request));

        WorkingBin? impossible = original.FirstOrDefault(bin => bin.Probability == 0 && bin.Observed > 0);
        if (impossible is not null)
        {
            IReadOnlyList<GoodnessOfFitBinResult> incompatibleRows = original.Select(bin => ToResult(bin, sampleSize)).ToArray();
            var warnings = BuildWarnings(request, fromFrequencyTable);
            warnings.Add($"Category '{impossible.Label}' has positive observed frequency and zero probability under the null model.");
            return new GoodnessOfFitTestResult(sampleSize, distribution, request.SignificanceLevel,
                double.PositiveInfinity, null, null, null, true, GoodnessOfFitValidity.NullModelIncompatible,
                "Reject the null hypothesis.", "Null-model support check; Pearson statistic is infinite for an impossible observed category.",
                warnings.AsReadOnly(), incompatibleRows);
        }

        List<WorkingBin> merged = MergeLowExpectedBins(original, sampleSize, request.MinimumExpectedFrequency);
        double expectedTotal = merged.Sum(bin => bin.Probability * sampleSize);
        if (Math.Abs(expectedTotal - sampleSize) > Math.Max(1e-7, sampleSize * ProbabilityTolerance))
            throw new InvalidOperationException("Expected frequencies were not conserved after bin construction.");

        List<GoodnessOfFitBinResult> results = merged.Select(bin => ToResult(bin, sampleSize)).ToList();
        double statistic = results.Sum(row => row.ChiSquareContribution);
        int positiveBins = merged.Count(bin => bin.Probability > 0);
        int degreesOfFreedom = positiveBins - 1;
        var assumptions = BuildWarnings(request, fromFrequencyTable);
        GoodnessOfFitValidity validity;
        double? critical = null;
        double? pValue = null;
        bool? reject = null;
        string decision;
        int? reportedDegreesOfFreedom = null;
        if (sampleSize < 10 || positiveBins < 2 || merged.Any(bin => bin.Probability > 0 && bin.Probability * sampleSize + 1e-10 < request.MinimumExpectedFrequency))
        {
            validity = GoodnessOfFitValidity.InsufficientSampleSize;
            decision = "Inference unavailable: sample size or final expected frequencies are insufficient for the chi-square approximation.";
            assumptions.Add("The statistic is descriptive only because the conventional expected-frequency/sample-size conditions are not met.");
        }
        else if (request.ParameterMode == GoodnessOfFitParameterMode.EstimatedFromSample)
        {
            validity = GoodnessOfFitValidity.InferenceUnavailable;
            decision = "Inference unavailable for fitted parameters without a calibrated parametric bootstrap.";
            assumptions.Add("Parameters were estimated from these observations; ordinary fixed-parameter chi-square calibration is not used. A parametric bootstrap would need to refit and rebuild bins for every replicate.");
        }
        else if (degreesOfFreedom <= 0)
        {
            validity = GoodnessOfFitValidity.InsufficientSampleSize;
            decision = "Inference unavailable because the final positive-probability bins give non-positive degrees of freedom.";
        }
        else
        {
            validity = GoodnessOfFitValidity.Valid;
            reportedDegreesOfFreedom = degreesOfFreedom;
            critical = DistributionCdfService.ChiSquareCriticalValue(request.SignificanceLevel, degreesOfFreedom);
            pValue = DistributionCdfService.ChiSquareSurvival(statistic, degreesOfFreedom);
            reject = pValue < request.SignificanceLevel;
            decision = reject.Value ? "Reject the null hypothesis." : "Fail to reject the null hypothesis.";
            assumptions.Add("Pearson chi-square right-tail calibration uses fixed externally specified parameters and final pooled bins with expected count at least the configured minimum.");
        }

        return new GoodnessOfFitTestResult(sampleSize, distribution, request.SignificanceLevel, statistic,
            reportedDegreesOfFreedom, critical, pValue, reject, validity, decision,
            "Pearson chi-square goodness-of-fit; expected frequencies are not rounded before contributions are calculated.",
            assumptions.AsReadOnly(), results.AsReadOnly());
    }

    public IReadOnlyList<double> GenerateIndependentSample(GoodnessOfFitDistribution distribution, int sampleSize, int seed)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        if (sampleSize < 1 || sampleSize > 10_000_000) throw new ArgumentOutOfRangeException(nameof(sampleSize));
        if (distribution.Type == GoodnessOfFitDistributionType.Categorical) ValidateCategorical(distribution);
        else _ = _cdf.CumulativeProbability(distribution, 0); // validates supported type and parameters
        var random = new SeededRandomSource(seed); // independent stream; never accesses simulation RNG state
        if (distribution.Type == GoodnessOfFitDistributionType.Poisson)
        {
            var counts = new double[sampleSize];
            for (int i = 0; i < sampleSize; i++) counts[i] = SamplePoisson(distribution.PoissonMean, random.NextDouble());
            return Array.AsReadOnly(counts);
        }
        if (distribution.Type == GoodnessOfFitDistributionType.Categorical)
        {
            ValidateCategorical(distribution);
            double[] probabilities = distribution.CategoryProbabilities!.ToArray();
            var categories = new double[sampleSize];
            for (int i = 0; i < categories.Length; i++)
            {
                double u = random.NextDouble();
                double cumulative = 0;
                int category = probabilities.Length - 1;
                for (int j = 0; j < probabilities.Length; j++)
                {
                    cumulative += probabilities[j];
                    if (u < cumulative) { category = j; break; }
                }
                categories[i] = category;
            }
            return Array.AsReadOnly(categories);
        }

        if (distribution.Type == GoodnessOfFitDistributionType.Normal)
        {
            var values = new double[sampleSize];
            for (int i = 0; i < sampleSize; i++)
            {
                double u1 = Math.Max(random.NextDouble(), double.Epsilon);
                double u2 = random.NextDouble();
                values[i] = distribution.Mean + distribution.StandardDeviation *
                    Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
            }
            return Array.AsReadOnly(values);
        }

        if (distribution.Type == GoodnessOfFitDistributionType.Uniform && distribution.Minimum < 0)
        {
            var values = new double[sampleSize];
            for (int i = 0; i < sampleSize; i++) values[i] = distribution.Minimum + (distribution.Maximum - distribution.Minimum) * random.NextDouble();
            return Array.AsReadOnly(values);
        }

        DistributionConfiguration configuration = ToSamplerConfiguration(distribution);
        IDistributionSampler sampler = DistributionSamplerFactory.Create(configuration);
        var sample = new double[sampleSize];
        for (int i = 0; i < sample.Length; i++) sample[i] = sampler.Sample(random);
        return Array.AsReadOnly(sample);
    }

    private List<WorkingBin> BuildFrequencyBins(IReadOnlyList<ObservedFrequencyBin> inputs, GoodnessOfFitDistribution distribution)
    {
        if (inputs.Count < 1) throw new ArgumentException("At least one observed frequency bin is required.");
        bool discrete = distribution.Type is GoodnessOfFitDistributionType.Poisson or GoodnessOfFitDistributionType.Categorical;
        ValidateOrderedBins(inputs.Select(item => item.Bin).ToArray(), discrete);
        if (distribution.Type == GoodnessOfFitDistributionType.Categorical && inputs.Count != distribution.CategoryProbabilities!.Count)
            throw new ArgumentException("Observed category count must match the categorical reference probabilities.", nameof(inputs));
        return inputs.Select(item =>
        {
            if (item.ObservedFrequency < 0) throw new ArgumentOutOfRangeException(nameof(inputs), "Observed counts cannot be negative.");
            return new WorkingBin(item.Bin.Label, item.Bin, item.ObservedFrequency,
                _cdf.IntervalProbability(distribution, item.Bin), [item.Bin.Label]);
        }).ToList();
    }

    private List<WorkingBin> BuildRawBins(GoodnessOfFitTestRequest request,
        GoodnessOfFitDistribution distribution, double[] observations)
    {
        bool discrete = distribution.Type is GoodnessOfFitDistributionType.Poisson or GoodnessOfFitDistributionType.Categorical;
        GoodnessOfFitBinSpec[] specs = discrete
            ? BuildDiscreteSpecs(distribution, observations, request)
            : BuildContinuousSpecs(distribution, observations, request);
        ValidateOrderedBins(specs, discrete);
        var bins = specs.Select(spec => new WorkingBin(spec.Label, spec, 0,
            _cdf.IntervalProbability(distribution, spec), [spec.Label])).ToList();
        foreach (double value in observations)
        {
            if (discrete &&
                (value < 0 || value != Math.Truncate(value)))
                throw new ArgumentException("Discrete goodness-of-fit data must be non-negative integer counts or category indexes.", nameof(observations));
            int index = bins.FindIndex(bin => Contains(bin.Spec, value, discrete));
            if (index < 0) throw new ArgumentException($"Observation {value:G17} is not covered by any bin; no observations are discarded.", nameof(observations));
            bins[index] = bins[index] with { Observed = checked(bins[index].Observed + 1) };
        }
        return bins;
    }

    private GoodnessOfFitBinSpec[] BuildDiscreteSpecs(GoodnessOfFitDistribution distribution,
        double[] observations, GoodnessOfFitTestRequest request)
    {
        if (distribution.Type == GoodnessOfFitDistributionType.Categorical)
        {
            ValidateCategorical(distribution);
            return Enumerable.Range(0, distribution.CategoryProbabilities!.Count).Select(i =>
                new GoodnessOfFitBinSpec($"Category {i}", i, i + 1, DiscreteValue: i,
                    SuppliedProbability: distribution.CategoryProbabilities[i])).ToArray();
        }
        if (request.AutomaticBins)
        {
            int highest = Math.Max(4, observations.Max(value => checked((int)Math.Ceiling(value))));
            highest = Math.Min(highest, 100_000);
            var specs = Enumerable.Range(0, highest + 1)
                .Select(value => new GoodnessOfFitBinSpec(value.ToString(), value, value + 1, value)).ToList();
            specs.Add(new GoodnessOfFitBinSpec($">={highest + 1}", highest + 1, null, IsUpperTail: true));
            return specs.ToArray();
        }
        double[] boundaries = request.CustomBoundaries.ToArray();
        ValidateBoundaries(boundaries, integer: true);
        if (boundaries[0] != 1 || boundaries.Zip(boundaries.Skip(1), (a, b) => b == a + 1).Any(isAdjacent => !isAdjacent))
            throw new ArgumentException("Custom Poisson bins require consecutive integer cut points beginning at 1; the last cut defines the start of the upper tail.");
        int maximum = checked((int)boundaries[^1]);
        var bins = Enumerable.Range(0, maximum)
            .Select(value => new GoodnessOfFitBinSpec(value.ToString(), value, value + 1, value)).ToList();
        bins.Add(new GoodnessOfFitBinSpec($">={maximum}", maximum, null, IsUpperTail: true));
        return bins.ToArray();
    }

    private GoodnessOfFitBinSpec[] BuildContinuousSpecs(GoodnessOfFitDistribution distribution,
        double[] observations, GoodnessOfFitTestRequest request)
    {
        double[] boundaries;
        if (!request.AutomaticBins)
        {
            boundaries = request.CustomBoundaries.ToArray();
            ValidateBoundaries(boundaries, integer: false);
        }
        else
        {
            int count = Math.Clamp((int)(observations.Length / request.MinimumExpectedFrequency), 2, 10);
            if (count == 2 && observations.Length < 2 * request.MinimumExpectedFrequency) count = 1;
            if (count == 1) return [new GoodnessOfFitBinSpec("All observations", null, null)];
            boundaries = Enumerable.Range(1, count - 1)
                .Select(i => Quantile(distribution, (double)i / count)).ToArray();
        }
        var specs = new List<GoodnessOfFitBinSpec>
        {
            new($"(-∞, {boundaries[0]:G6})", null, boundaries[0])
        };
        for (int i = 0; i < boundaries.Length - 1; i++)
            specs.Add(new GoodnessOfFitBinSpec($"[{boundaries[i]:G6}, {boundaries[i + 1]:G6})", boundaries[i], boundaries[i + 1]));
        specs.Add(new GoodnessOfFitBinSpec($"[{boundaries[^1]:G6}, +∞)", boundaries[^1], null, IsUpperTail: true));
        return specs.ToArray();
    }

    private static List<WorkingBin> MergeLowExpectedBins(List<WorkingBin> bins, int n, double minimum)
    {
        var merged = new List<WorkingBin>();
        WorkingBin? pending = null;
        foreach (WorkingBin bin in bins)
        {
            if (bin.Probability == 0)
            {
                if (pending is not null) { merged.Add(pending); pending = null; }
                merged.Add(bin);
                continue;
            }
            pending = pending is null ? bin : Combine(pending, bin);
            if (pending.Probability * n >= minimum) { merged.Add(pending); pending = null; }
        }
        if (pending is not null)
        {
            if (merged.Count > 0 && merged[^1].Probability > 0)
                merged[^1] = Combine(merged[^1], pending);
            else merged.Add(pending);
        }
        return merged;
    }

    private static WorkingBin Combine(WorkingBin left, WorkingBin right) => new(
        $"{left.Label} ∪ {right.Label}",
        new GoodnessOfFitBinSpec($"{left.Label} ∪ {right.Label}", left.Spec.LowerBound,
            right.Spec.UpperBound, IsUpperTail: right.Spec.IsUpperTail),
        checked(left.Observed + right.Observed), left.Probability + right.Probability,
        left.OriginalCategories.Concat(right.OriginalCategories).ToArray());

    private static GoodnessOfFitBinResult ToResult(WorkingBin bin, int n)
    {
        double expected = n * bin.Probability;
        double difference = bin.Observed - expected;
        double contribution = expected > 0 ? difference * difference / expected : 0;
        return new GoodnessOfFitBinResult(bin.Label, bin.Observed, bin.Probability,
            expected, difference, difference * difference, contribution, bin.OriginalCategories);
    }

    private static bool Contains(GoodnessOfFitBinSpec bin, double value, bool discrete)
    {
        if (discrete)
        {
            if (bin.IsUpperTail) return value >= (bin.LowerBound ?? 0);
            return bin.DiscreteValue == checked((int)value);
        }
        return (bin.LowerBound is null || value >= bin.LowerBound.Value) &&
            (bin.UpperBound is null || value < bin.UpperBound.Value);
    }

    private double Quantile(GoodnessOfFitDistribution distribution, double probability)
    {
        double low = distribution.Type switch
        {
            GoodnessOfFitDistributionType.Uniform => distribution.Minimum,
            GoodnessOfFitDistributionType.Exponential or GoodnessOfFitDistributionType.Gamma or GoodnessOfFitDistributionType.Erlang or GoodnessOfFitDistributionType.PositiveTruncatedNormal => 0,
            _ => distribution.Mean - 12 * distribution.StandardDeviation
        };
        double high = distribution.Type == GoodnessOfFitDistributionType.Uniform
            ? distribution.Maximum
            : Math.Max(low + 1, distribution.Mean + 8 * distribution.StandardDeviation + 8 / Math.Max(distribution.Rate, 1e-6));
        while (_cdf.CumulativeProbability(distribution, high) < probability)
        {
            high = high > 0 ? high * 2 : high + 1;
            if (!double.IsFinite(high) || high > 1e300) throw new ArithmeticException("Automatic bin quantile could not be bracketed.");
        }
        for (int i = 0; i < 160; i++)
        {
            double mid = low + (high - low) / 2;
            if (_cdf.CumulativeProbability(distribution, mid) < probability) low = mid;
            else high = mid;
        }
        return (low + high) / 2;
    }

    private static GoodnessOfFitDistribution FitDistribution(GoodnessOfFitDistribution template,
        double[] observations, bool fromFrequencies)
    {
        if (fromFrequencies) throw new ArgumentException("Parameter fitting from grouped frequency data is not supported; provide raw observations.");
        if (observations.Length < 2) throw new ArgumentException("At least two raw observations are required to estimate parameters.");
        if (template.Type == GoodnessOfFitDistributionType.Deterministic || template.Type == GoodnessOfFitDistributionType.Empirical ||
            template.Type == GoodnessOfFitDistributionType.PositiveTruncatedNormal)
            throw new NotSupportedException($"Parameter fitting for {template.Type} is not implemented; calibrated inference is unavailable.");
        if (template.Type == GoodnessOfFitDistributionType.Categorical)
            throw new NotSupportedException("Fitting categorical probabilities requires a declared category structure and a calibrated multinomial procedure.");
        double mean = observations.Average();
        double variance = observations.Sum(value => (value - mean) * (value - mean)) / observations.Length;
        return template.Type switch
        {
            GoodnessOfFitDistributionType.Poisson when observations.All(x => x >= 0 && x == Math.Truncate(x)) => template with { PoissonMean = mean },
            GoodnessOfFitDistributionType.Exponential when mean > 0 => template with { Rate = 1 / mean },
            GoodnessOfFitDistributionType.Normal when variance > 0 => template with { Mean = mean, StandardDeviation = Math.Sqrt(variance) },
            GoodnessOfFitDistributionType.Uniform when observations.Max() > observations.Min() => template with { Minimum = observations.Min(), Maximum = observations.Max() },
            GoodnessOfFitDistributionType.Gamma when mean > 0 && variance > 0 => template with { Shape = mean * mean / variance, Scale = variance / mean },
            GoodnessOfFitDistributionType.Erlang when mean > 0 => template with { Rate = template.ErlangShape / mean },
            _ => throw new ArgumentException("The selected family cannot be fitted from these observations or the sample is degenerate.")
        };
    }

    private static DistributionConfiguration ToSamplerConfiguration(GoodnessOfFitDistribution d) => d.Type switch
    {
        GoodnessOfFitDistributionType.Exponential => new() { DistributionType = DistributionType.Exponential, Rate = d.Rate },
        GoodnessOfFitDistributionType.Uniform => new() { DistributionType = DistributionType.Uniform, Minimum = d.Minimum, Maximum = d.Maximum },
        GoodnessOfFitDistributionType.PositiveTruncatedNormal => new() { DistributionType = DistributionType.Normal, Mean = d.Mean, StandardDeviation = d.StandardDeviation },
        GoodnessOfFitDistributionType.Gamma => new() { DistributionType = DistributionType.Gamma, GammaShape = d.Shape, Scale = d.Scale },
        GoodnessOfFitDistributionType.Erlang => new() { DistributionType = DistributionType.Erlang, Shape = d.ErlangShape, Rate = d.Rate },
        _ => throw new NotSupportedException($"{d.Type} does not use an existing duration sampler.")
    };

    private static double SamplePoisson(double mean, double uniform)
    {
        double mass = Math.Exp(-mean);
        double cumulative = mass;
        int value = 0;
        while (uniform > cumulative && value < 100_000)
        {
            value++;
            mass *= mean / value;
            cumulative += mass;
        }
        if (value == 100_000) throw new InvalidOperationException("Poisson sample exceeded the bounded inverse-CDF limit.");
        return value;
    }

    private static void ValidateRequest(GoodnessOfFitTestRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Distribution);
        if (!Enum.IsDefined(request.InputMode) || !Enum.IsDefined(request.ParameterMode)) throw new ArgumentOutOfRangeException(nameof(request));
        if (!double.IsFinite(request.SignificanceLevel) || request.SignificanceLevel <= 0 || request.SignificanceLevel >= 1)
            throw new ArgumentOutOfRangeException(nameof(request.SignificanceLevel), "Significance level must be strictly between zero and one.");
        if (!double.IsFinite(request.MinimumExpectedFrequency) || request.MinimumExpectedFrequency < 1)
            throw new ArgumentOutOfRangeException(nameof(request.MinimumExpectedFrequency), "Minimum expected frequency must be finite and at least one.");
        if (request.InputMode == GoodnessOfFitInputMode.IndependentlyGenerated && request.GeneratedSampleSize < 1)
            throw new ArgumentOutOfRangeException(nameof(request.GeneratedSampleSize));
        if (request.InputMode is GoodnessOfFitInputMode.SimulationServiceSamples or GoodnessOfFitInputMode.SimulationInterarrivalSamples && request.Observations.Count == 0)
            throw new ArgumentException("Simulation sample mode requires explicitly supplied completed service durations or interarrival intervals.", nameof(request));
    }

    private static void ValidateBoundaries(double[] boundaries, bool integer)
    {
        if (boundaries.Length == 0 || boundaries.Any(value => !double.IsFinite(value)) ||
            boundaries.Zip(boundaries.Skip(1), (a, b) => a >= b).Any(outOfOrder) ||
            integer && boundaries.Any(value => value != Math.Truncate(value)))
            throw new ArgumentException("Bin boundaries must be finite, strictly increasing, and integer-valued for Poisson bins.");
        static bool outOfOrder(bool value) => value;
    }

    private static void ValidateOrderedBins(IReadOnlyList<GoodnessOfFitBinSpec> bins, bool discrete)
    {
        if (bins.Count == 0) throw new ArgumentException("At least one bin is required.");
        if (bins.Any(bin => string.IsNullOrWhiteSpace(bin.Label))) throw new ArgumentException("Every bin requires a label.");
        if (bins.Select(bin => bin.Label).Distinct(StringComparer.Ordinal).Count() != bins.Count)
            throw new ArgumentException("Bin labels must be unique.");
        if (discrete)
        {
            if (bins.All(bin => bin.DiscreteValue is not null) && bins.Select((bin, i) => bin.DiscreteValue == i).All(x => x))
            {
                if (bins.Any(bin => bin.IsUpperTail)) throw new ArgumentException("Categorical categories cannot contain an overflow tail.");
                return;
            }
            if (bins[0].DiscreteValue is not 0 && bins[0].LowerBound is not 0)
                throw new ArgumentException("Poisson categories must account for the lower tail starting at zero.");
            if (!bins[^1].IsUpperTail) throw new ArgumentException("Poisson categories must include a final upper-tail bin.");
            double expectedLower = 0;
            for (int i = 0; i < bins.Count; i++)
            {
                GoodnessOfFitBinSpec bin = bins[i];
                if (bin.LowerBound != expectedLower || bin.LowerBound is not double lower || lower != Math.Truncate(lower))
                    throw new ArgumentException("Poisson count bins must be adjacent integer ranges beginning at zero.");
                if (i == bins.Count - 1)
                {
                    if (!bin.IsUpperTail || bin.UpperBound is not null) throw new ArgumentException("The last Poisson category must be an unbounded upper tail.");
                    continue;
                }
                if (bin.IsUpperTail || bin.UpperBound is not double upper || upper <= lower || upper != Math.Truncate(upper))
                    throw new ArgumentException("Poisson interior categories must be finite non-empty integer ranges.");
                expectedLower = upper;
            }
            return;
        }
        if (bins[0].LowerBound is not null || bins[^1].UpperBound is not null)
            throw new ArgumentException("Continuous bins must include both lower and upper tails.");
        for (int i = 0; i < bins.Count; i++)
        {
            GoodnessOfFitBinSpec bin = bins[i];
            if (bin.LowerBound is double lower && !double.IsFinite(lower) || bin.UpperBound is double upper && !double.IsFinite(upper))
                throw new ArgumentException("Finite bin boundaries must be finite numbers.");
            if (bin.LowerBound is double lo && bin.UpperBound is double hi && hi <= lo)
                throw new ArgumentException("Bin intervals must have positive width.");
            if (i > 0 && bins[i - 1].UpperBound != bin.LowerBound)
                throw new ArgumentException("Bins must be ordered, adjacent, and non-overlapping.");
        }
    }

    private static List<string> BuildWarnings(GoodnessOfFitTestRequest request, bool grouped)
    {
        var warnings = new List<string>
        {
            "Null hypothesis: the observations follow the specified probability distribution.",
            "Alternative hypothesis: the observations do not follow the specified probability distribution.",
            grouped ? "Input consists of observed grouped frequencies; grouped data cannot be treated as raw observations." : "Raw observations are assigned to half-open intervals [lower, upper); the final tail includes its lower boundary."
        };
        if (request.InputMode == GoodnessOfFitInputMode.SimulationServiceSamples)
            warnings.Add("Completed service requirements from one queue run may be dependent through shared random stream or operating conditions; they are not guaranteed IID.");
        if (request.InputMode == GoodnessOfFitInputMode.SimulationInterarrivalSamples)
            warnings.Add("Only explicitly supplied successive interarrival intervals are tested; cumulative arrival timestamps, waiting times, and queue lengths are not IID durations.");
        if (request.InputMode == GoodnessOfFitInputMode.IndependentlyGenerated)
            warnings.Add($"A separate goodness-of-fit random stream with seed {request.RandomSeed} generated the observations; it does not share simulation RNG state.");
        if (request.Distribution.Type is GoodnessOfFitDistributionType.Deterministic or GoodnessOfFitDistributionType.Empirical)
            warnings.Add("Classical continuous/discrete chi-square calibration is not applicable to this point-mass or unspecified empirical reference.");
        return warnings;
    }

    private static void ValidateCategorical(GoodnessOfFitDistribution distribution)
    {
        IReadOnlyList<double>? probabilities = distribution.CategoryProbabilities;
        if (probabilities is null || probabilities.Count < 2 || probabilities.Any(p => !double.IsFinite(p) || p < 0) ||
            Math.Abs(probabilities.Sum() - 1) > 1e-12)
            throw new ArgumentException("Categorical probabilities must be non-negative, include at least two categories, and sum to one.");
    }

    private sealed record WorkingBin(string Label, GoodnessOfFitBinSpec Spec, long Observed,
        double Probability, IReadOnlyList<string> OriginalCategories);
}
