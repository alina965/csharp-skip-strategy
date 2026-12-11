using System.Numerics;

public sealed class SkipStrategy : ISkipStrategy
{
    public const double DefaultFuturePleasurePerDay = 3.5;
    public const double DefaultRiskMultiplier = 0.85;
    public const double DefaultReserve = 0;
    private const int SubjectCount = 6;
    private const int SemesterDays = 100;
    private const uint AllRules = (1u << 21) - 1;
    private const uint CopyRules = (1u << SubjectCount) - 1;
    private static readonly uint[] Predictions = CreatePredictions();
    private readonly double _futurePleasurePerDay;
    private readonly double _riskMultiplier;
    private readonly double _reserve;

    public string Name => "SkipStrategy";

    public SkipStrategy()
        : this(DefaultFuturePleasurePerDay, DefaultRiskMultiplier, DefaultReserve) { }

    public SkipStrategy(double futurePleasurePerDay,
        double riskMultiplier = DefaultRiskMultiplier, double reserve = DefaultReserve)
    {
        if (!double.IsFinite(futurePleasurePerDay) || futurePleasurePerDay < 0)
            throw new ArgumentOutOfRangeException(nameof(futurePleasurePerDay));
        if (!double.IsFinite(riskMultiplier) || riskMultiplier <= 0)
            throw new ArgumentOutOfRangeException(nameof(riskMultiplier));
        if (!double.IsFinite(reserve) || reserve < 0)
            throw new ArgumentOutOfRangeException(nameof(reserve));
        _futurePleasurePerDay = futurePleasurePerDay;
        _riskMultiplier = riskMultiplier;
        _reserve = reserve;
    }

    public bool[] DecideDay(int day, IReadOnlyStudentHistory history)
    {
        if (day is < 1 or > SemesterDays)
            throw new ArgumentOutOfRangeException(nameof(day));
        ArgumentNullException.ThrowIfNull(history);

        Span<uint> candidates = stackalloc uint[SubjectCount];
        candidates.Fill(AllRules);
        var yesterday = 0;
        var pleasure = day - 1;

        for (var previousDay = 1; previousDay < day; previousDay++)
        {
            var today = 0;
            for (var subject = 0; subject < SubjectCount; subject++)
            {
                var attended = history.Attended(previousDay, (Subject)subject);
                var asked = history.WasAsked(previousDay, (Subject)subject);
                if (attended && !asked.HasValue)
                    return AttendAll();
                if (!attended)
                    pleasure++;
                if (asked == true)
                    today |= 1 << subject;
            }

            var predictingOne = Predictions[yesterday];
            for (var subject = 0; subject < SubjectCount; subject++)
                candidates[subject] &= (today & (1 << subject)) != 0
                    ? predictingOne
                    : AllRules ^ predictingOne;
            yesterday = today;
        }

        var randomWeight = Math.ScaleB(30, -(day - 1));
        var prediction = Predictions[yesterday];
        Span<double> safeProbability = stackalloc double[SubjectCount];
        for (var subject = 0; subject < SubjectCount; subject++)
        {
            var totalWeight = RuleWeight(candidates[subject]) + randomWeight;
            var askedWeight = RuleWeight(candidates[subject] & prediction) + randomWeight / 2;
            safeProbability[subject] = 1 - askedWeight / totalWeight;
        }

        var riskCost = _riskMultiplier *
            (pleasure + 1 + (SemesterDays - day) * _futurePleasurePerDay + _reserve);
        Span<double> survival = stackalloc double[1 << SubjectCount];
        survival[0] = 1;
        var bestMask = 0;
        var bestValue = riskCost;

        for (var mask = 1; mask < survival.Length; mask++)
        {
            var subject = BitOperations.TrailingZeroCount((uint)mask);
            var otherSubjects = mask & (mask - 1);
            survival[mask] = survival[otherSubjects] * safeProbability[subject];
            var value = survival[mask] * (riskCost + BitOperations.PopCount((uint)mask));
            if (value > bestValue)
            {
                bestValue = value;
                bestMask = mask;
            }
        }

        var result = new bool[SubjectCount];
        for (var subject = 0; subject < SubjectCount; subject++)
            result[subject] = (bestMask & (1 << subject)) == 0;
        return result;
    }

    private static int RuleWeight(uint rules) =>
        5 * BitOperations.PopCount(rules & CopyRules) +
        2 * BitOperations.PopCount(rules & (AllRules ^ CopyRules));

    private static bool[] AttendAll() => [true, true, true, true, true, true];

    private static uint[] CreatePredictions()
    {
        var result = new uint[1 << SubjectCount];
        for (var state = 0; state < result.Length; state++)
        {
            var rule = 0;
            for (var a = 0; a < SubjectCount; a++, rule++)
                if ((state & (1 << a)) != 0)
                    result[state] |= 1u << rule;

            for (var a = 0; a < SubjectCount; a++)
            for (var b = a + 1; b < SubjectCount; b++, rule++)
                if (((state >> a) & 1) != ((state >> b) & 1))
                    result[state] |= 1u << rule;
        }
        return result;
    }
}
