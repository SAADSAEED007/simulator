using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Engine.Analysis;

/// <summary>One-sample two-sided KS test with exact finite-sample Durbin matrix calibration for n≤200.</summary>
public sealed class KolmogorovSmirnovTestService(
    IDistributionCdfService cdf,
    IGoodnessOfFitService goodnessOfFit) : IKolmogorovSmirnovTestService
{
    private const int ExactMaximumN = 200;
    private const int MaximumBootstrapReplications = 50_000;
    private readonly IDistributionCdfService _cdf = cdf ?? throw new ArgumentNullException(nameof(cdf));
    private readonly IGoodnessOfFitService _goodnessOfFit = goodnessOfFit ?? throw new ArgumentNullException(nameof(goodnessOfFit));

    public async Task<KolmogorovSmirnovTestResult> TestAsync(
        KolmogorovSmirnovTestRequest request,
        CancellationToken cancellationToken = default,
        IProgress<KolmogorovSmirnovBootstrapProgress>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        return await Task.Run(() => Calculate(request, cancellationToken, progress), cancellationToken).ConfigureAwait(false);
    }

    private KolmogorovSmirnovTestResult Calculate(KolmogorovSmirnovTestRequest request,
        CancellationToken cancellationToken, IProgress<KolmogorovSmirnovBootstrapProgress>? progress)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsContinuous(request.Distribution.Type) || request.InputMode == GoodnessOfFitInputMode.ObservedFrequencyTable)
            return Unsupported(request);

        double[] observations = request.InputMode == GoodnessOfFitInputMode.IndependentlyGenerated
            ? _goodnessOfFit.GenerateIndependentSample(request.Distribution, request.GeneratedSampleSize, request.RandomSeed).ToArray()
            : request.Observations.ToArray();
        if (observations.Length == 0) throw new ArgumentException("At least one raw observation is required.", nameof(request));
        if (observations.Any(value => !double.IsFinite(value)))
            throw new ArgumentException("KS observations must all be finite.", nameof(request));

        bool fitted = request.ParameterMode == GoodnessOfFitParameterMode.EstimatedFromSample;
        GoodnessOfFitDistribution testedDistribution = request.Distribution;
        bool bootstrapSupported = fitted && TryFit(request.Distribution, observations, out testedDistribution);
        (double dPlus, double dMinus, KolmogorovSmirnovPointResult[] rows) = CalculateStatistic(observations, testedDistribution, cancellationToken);
        double d = Math.Max(dPlus, dMinus);
        bool ties = observations.Distinct().Count() != observations.Length;
        var warnings = BuildWarnings(request, ties);
        double? critical;
        double? pValue;
        double? standardError = null;
        bool? reject;
        GoodnessOfFitValidity validity;
        string method;
        int? repetitions = null;

        if (fitted && !bootstrapSupported)
        {
            validity = GoodnessOfFitValidity.InferenceUnavailable;
            critical = null;
            pValue = null;
            reject = null;
            method = "Observed KS statistic against fitted parameters; calibrated inference unavailable for this fitted family.";
            warnings.Add($"A supported, reliable bootstrap fitting procedure is unavailable for {request.Distribution.Type}; no fully specified KS calibration was applied.");
        }
        else if (fitted)
        {
            var bootstrapStatistics = new double[request.BootstrapReplications];
            int exceedances = 0;
            for (int i = 0; i < bootstrapStatistics.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IReadOnlyList<double> generated = _goodnessOfFit.GenerateIndependentSample(
                    testedDistribution, observations.Length, unchecked(request.BootstrapSeed + i));
                double[] replicate = generated.ToArray();
                if (!TryFit(testedDistribution, replicate, out GoodnessOfFitDistribution replicateFit))
                    throw new InvalidOperationException("A bootstrap replicate could not be refitted; calibrated inference was aborted.");
                var replicateResult = CalculateStatistic(replicate, replicateFit, cancellationToken);
                double statistic = Math.Max(replicateResult.DPlus, replicateResult.DMinus);
                bootstrapStatistics[i] = statistic;
                if (statistic >= d) exceedances++;
                if ((i + 1) % 10 == 0 || i + 1 == bootstrapStatistics.Length)
                    progress?.Report(new KolmogorovSmirnovBootstrapProgress(i + 1, bootstrapStatistics.Length));
            }
            pValue = (1d + exceedances) / (bootstrapStatistics.Length + 1d);
            standardError = Math.Sqrt(pValue.Value * (1 - pValue.Value) / (bootstrapStatistics.Length + 1d));
            Array.Sort(bootstrapStatistics);
            int criticalIndex = Math.Clamp((int)Math.Ceiling((1 - request.SignificanceLevel) * bootstrapStatistics.Length) - 1,
                0, bootstrapStatistics.Length - 1);
            critical = bootstrapStatistics[criticalIndex];
            reject = pValue < request.SignificanceLevel;
            validity = GoodnessOfFitValidity.Valid;
            repetitions = bootstrapStatistics.Length;
            method = $"Parametric bootstrap KS calibration; {repetitions} replicates, each generated from the fitted model and refitted before recalculating D.";
            warnings.Add("Bootstrap p-value uses (1 + exceedances)/(B + 1); critical value is the empirical (1−alpha) bootstrap quantile.");
            warnings.Add($"Approximate Monte Carlo standard error of the p-value: {standardError:G6}.");
        }
        else
        {
            validity = GoodnessOfFitValidity.Valid;
            if (observations.Length <= ExactMaximumN)
            {
                pValue = ExactSurvival(observations.Length, d);
                critical = ExactCriticalValue(observations.Length, request.SignificanceLevel);
                method = "Exact finite-sample two-sided one-sample KS distribution (Durbin matrix with closed-form edge cases).";
            }
            else
            {
                double correction = Math.Sqrt(observations.Length) + 0.12 + 0.11 / Math.Sqrt(observations.Length);
                pValue = AsymptoticSurvival(correction * d);
                critical = AsymptoticCriticalValue(request.SignificanceLevel) / correction;
                method = "Stephens finite-sample corrected asymptotic KS distribution; used only for n>200.";
                warnings.Add("Critical value and p-value are asymptotic approximations because the sample exceeds the exact matrix-calculation limit.");
            }
            reject = pValue < request.SignificanceLevel;
        }

        string decision = validity == GoodnessOfFitValidity.Valid
            ? reject == true ? "Reject the null hypothesis." : "Fail to reject the null hypothesis."
            : "Inference unavailable; no reject/fail-to-reject decision is reported.";
        return new KolmogorovSmirnovTestResult(observations.Length, testedDistribution, request.SignificanceLevel,
            dPlus, dMinus, d, critical, pValue, standardError, reject, ties, validity, decision,
            method, repetitions, warnings.AsReadOnly(), Array.AsReadOnly(rows));
    }

    private (double DPlus, double DMinus, KolmogorovSmirnovPointResult[] Rows) CalculateStatistic(
        IReadOnlyList<double> values, GoodnessOfFitDistribution distribution, CancellationToken cancellationToken)
    {
        double[] sorted = values.Order().ToArray();
        var rows = new KolmogorovSmirnovPointResult[sorted.Length];
        double dPlus = 0;
        double dMinus = 0;
        for (int index = 0; index < sorted.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            double f = _cdf.CumulativeProbability(distribution, sorted[index]);
            if (!double.IsFinite(f) || f < 0 || f > 1)
                throw new ArithmeticException($"The reference CDF returned an invalid probability at observation {sorted[index]:G17}.");
            int groupStart = index;
            do { index++; }
            while (index < sorted.Length && sorted[index] == sorted[groupStart]);
            double lower = (double)groupStart / sorted.Length;
            double upper = (double)index / sorted.Length;
            double plus = upper - f;
            double minus = f - lower;
            dPlus = Math.Max(dPlus, plus);
            dMinus = Math.Max(dMinus, minus);
            for (int row = groupStart; row < index; row++)
                rows[row] = new KolmogorovSmirnovPointResult(row + 1, sorted[row], f, lower, upper, plus, minus);
        }
        return (Math.Max(0, dPlus), Math.Max(0, dMinus), rows);
    }

    private static bool TryFit(GoodnessOfFitDistribution template, IReadOnlyList<double> sample,
        out GoodnessOfFitDistribution fitted)
    {
        fitted = template;
        if (sample.Count < 2 || sample.Any(value => !double.IsFinite(value))) return false;
        if (template.Type is GoodnessOfFitDistributionType.Uniform or GoodnessOfFitDistributionType.PositiveTruncatedNormal)
            return false; // Uniform endpoints are non-regular; truncated-normal MLE is not implemented.
        double mean = sample.Average();
        double variance = sample.Sum(value => (value - mean) * (value - mean)) / sample.Count;
        switch (template.Type)
        {
            case GoodnessOfFitDistributionType.Exponential when sample.All(value => value >= 0) && mean > 0:
                fitted = template with { Rate = 1 / mean }; return double.IsFinite(fitted.Rate);
            case GoodnessOfFitDistributionType.Normal when variance > 0:
                fitted = template with { Mean = mean, StandardDeviation = Math.Sqrt(variance) }; return true;
            case GoodnessOfFitDistributionType.Gamma when sample.All(value => value > 0) && variance > 0:
                fitted = template with { Shape = mean * mean / variance, Scale = variance / mean };
                return double.IsFinite(fitted.Shape) && double.IsFinite(fitted.Scale) && fitted.Shape > 0 && fitted.Scale > 0;
            case GoodnessOfFitDistributionType.Erlang when sample.All(value => value > 0) && mean > 0 && template.ErlangShape > 0:
                fitted = template with { Rate = template.ErlangShape / mean }; return double.IsFinite(fitted.Rate);
            default: return false;
        }
    }

    private KolmogorovSmirnovTestResult Unsupported(KolmogorovSmirnovTestRequest request)
    {
        var warnings = new List<string>
        {
            "The classical one-sample KS reference distribution requires ungrouped observations and a fully specified continuous null distribution.",
            "Poisson/categorical counts, deterministic point masses, empirical discrete distributions, and grouped frequency tables are not calibrated by this classical test."
        };
        return new KolmogorovSmirnovTestResult(request.Observations.Count, request.Distribution,
            request.SignificanceLevel, double.NaN, double.NaN, double.NaN, null, null, null, null,
            false, GoodnessOfFitValidity.NotApplicable,
            "Classical continuous KS inference is not applicable to this input or reference distribution.",
            "Unsupported by the fully specified continuous one-sample KS procedure.", null,
            warnings.AsReadOnly(), []);
    }

    private static double ExactCriticalValue(int n, double alpha)
    {
        double low = 0;
        double high = 1;
        for (int i = 0; i < 90; i++)
        {
            double mid = (low + high) / 2;
            if (ExactCdf(n, mid) < 1 - alpha) low = mid;
            else high = mid;
        }
        return (low + high) / 2;
    }

    private static double ExactSurvival(int n, double d) => Math.Clamp(1 - ExactCdf(n, d), 0, 1);

    private static double ExactCdf(int n, double d)
    {
        if (d <= 0) return 0;
        if (d <= 0.5 / n) return 0;
        if (d <= 1d / n)
        {
            double factor = 2 * d - 1d / n;
            if (factor <= 0) return 0;
            return Math.Clamp(Math.Exp(LogFactorial(n) + n * Math.Log(factor)), 0, 1);
        }
        if (1 - 1d / n <= d && d < 1)
            return Math.Clamp(1 - 2 * Math.Pow(1 - d, n), 0, 1);
        if (d >= 1) return 1;

        int k = (int)Math.Ceiling(n * d);
        int dimension = 2 * k - 1;
        double h = Math.Clamp(k - n * d, 0, Math.BitDecrement(1d));
        var matrix = new double[dimension, dimension];
        for (int row = 0; row < dimension; row++)
        for (int column = 0; column < dimension; column++)
            matrix[row, column] = row - column + 1 >= 0 ? 1 : 0;

        for (int i = 0; i < dimension; i++)
        {
            matrix[i, 0] -= Math.Pow(h, i + 1);
            matrix[dimension - 1, i] -= Math.Pow(h, dimension - i);
        }
        if (h > 0.5) matrix[dimension - 1, 0] += Math.Pow(2 * h - 1, dimension);
        for (int row = 0; row < dimension; row++)
        for (int column = 0; column <= row; column++)
            matrix[row, column] /= Factorial(row - column + 1);

        double[,] power = MatrixPower(matrix, n);
        double result = power[k - 1, k - 1] * Math.Exp(LogFactorial(n) - n * Math.Log(n));
        return Math.Clamp(result, 0, 1);
    }

    private static double[,] MatrixPower(double[,] matrix, int exponent)
    {
        int size = matrix.GetLength(0);
        var result = new double[size, size];
        for (int i = 0; i < size; i++) result[i, i] = 1;
        double[,] factor = matrix;
        int remaining = exponent;
        while (remaining > 0)
        {
            if ((remaining & 1) != 0) result = Multiply(result, factor);
            remaining >>= 1;
            if (remaining > 0) factor = Multiply(factor, factor);
        }
        return result;
    }

    private static double[,] Multiply(double[,] left, double[,] right)
    {
        int size = left.GetLength(0);
        var product = new double[size, size];
        for (int i = 0; i < size; i++)
        for (int k = 0; k < size; k++)
        {
            double value = left[i, k];
            if (value == 0) continue;
            for (int j = 0; j < size; j++) product[i, j] += value * right[k, j];
        }
        return product;
    }

    private static double Factorial(int value)
    {
        double factorial = 1;
        for (int i = 2; i <= value; i++) factorial *= i;
        return factorial;
    }

    private static double LogFactorial(int value)
    {
        double sum = 0;
        for (int i = 2; i <= value; i++) sum += Math.Log(i);
        return sum;
    }

    private static double AsymptoticCriticalValue(double alpha)
    {
        double low = 0;
        double high = 10;
        for (int i = 0; i < 90; i++)
        {
            double middle = (low + high) / 2;
            if (AsymptoticSurvival(middle) > alpha) low = middle;
            else high = middle;
        }
        return (low + high) / 2;
    }

    private static double AsymptoticSurvival(double lambda)
    {
        if (lambda <= 0) return 1;
        double sum = 0;
        for (int k = 1; k < 100_000; k++)
        {
            double term = 2 * Math.Exp(-2 * k * k * lambda * lambda);
            if (term < 1e-16) break;
            sum += (k % 2 == 1 ? 1 : -1) * term;
        }
        return Math.Clamp(sum, 0, 1);
    }

    private static bool IsContinuous(GoodnessOfFitDistributionType type) => type is
        GoodnessOfFitDistributionType.Exponential or GoodnessOfFitDistributionType.Uniform or
        GoodnessOfFitDistributionType.Normal or GoodnessOfFitDistributionType.PositiveTruncatedNormal or
        GoodnessOfFitDistributionType.Gamma or GoodnessOfFitDistributionType.Erlang;

    private static void ValidateRequest(KolmogorovSmirnovTestRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Distribution);
        if (!Enum.IsDefined(request.ParameterMode) || !Enum.IsDefined(request.InputMode)) throw new ArgumentOutOfRangeException(nameof(request));
        if (!double.IsFinite(request.SignificanceLevel) || request.SignificanceLevel <= 0 || request.SignificanceLevel >= 1)
            throw new ArgumentOutOfRangeException(nameof(request.SignificanceLevel), "Significance level must be strictly between zero and one.");
        if (request.InputMode == GoodnessOfFitInputMode.IndependentlyGenerated && request.GeneratedSampleSize < 1)
            throw new ArgumentOutOfRangeException(nameof(request.GeneratedSampleSize));
        if (request.ParameterMode == GoodnessOfFitParameterMode.EstimatedFromSample &&
            (request.BootstrapReplications < 1 || request.BootstrapReplications > MaximumBootstrapReplications))
            throw new ArgumentOutOfRangeException(nameof(request.BootstrapReplications), $"Bootstrap replications must be between 1 and {MaximumBootstrapReplications}.");
        if (request.InputMode is GoodnessOfFitInputMode.SimulationServiceSamples or GoodnessOfFitInputMode.SimulationInterarrivalSamples && request.Observations.Count == 0)
            throw new ArgumentException("Simulation sample mode requires explicitly supplied service requirements or interarrival intervals.", nameof(request));
    }

    private static List<string> BuildWarnings(KolmogorovSmirnovTestRequest request, bool ties)
    {
        var warnings = new List<string>
        {
            "Null hypothesis: observations follow the specified continuous distribution; alternative: observations do not follow it.",
            "The classical one-sample KS calibration assumes IID, ungrouped observations and a fully specified continuous reference distribution unless bootstrap calibration is selected."
        };
        if (ties) warnings.Add("Tied observations were retained and ranked exactly; ties have probability zero under an ideal continuous null and can affect classical calibration.");
        if (request.InputMode == GoodnessOfFitInputMode.SimulationServiceSamples)
            warnings.Add("Required service durations from a shared simulation run are not guaranteed independent; operating conditions and random-stream use may induce dependence.");
        if (request.InputMode == GoodnessOfFitInputMode.SimulationInterarrivalSamples)
            warnings.Add("Only explicit successive interarrival intervals are tested. Cumulative arrival timestamps, waiting times, and queue lengths are not treated as IID durations.");
        if (request.InputMode == GoodnessOfFitInputMode.IndependentlyGenerated)
            warnings.Add($"The configured sample was generated from a separate reproducible random stream with seed {request.RandomSeed}.");
        return warnings;
    }
}
