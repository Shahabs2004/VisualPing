namespace VisualPing.Models;

public sealed class ProbeHistory : IProbeHistory
{
    private ProbeSample?[] _samples;
    private readonly object _sync = new();
    private int _start;
    private int _count;
    private int _successfulCount;
    private int _latencyCount;
    private double _totalLatency;

    public ProbeHistory(int capacity)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));

        Capacity = capacity;
        _samples = new ProbeSample[capacity];
    }

    public int Capacity { get; private set; }

    public int Count
    {
        get
        {
            lock (_sync)
                return _count;
        }
    }

    public void Add(ProbeSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);

        lock (_sync)
        {
            var writeIndex = (_start + _count) % Capacity;
            var overwritten = _samples[writeIndex];

            if (overwritten is not null)
            {
                RemoveFromTotals(overwritten);
                _start = (_start + 1) % Capacity;
            }
            else
            {
                _count++;
            }

            _samples[writeIndex] = sample;
            AddToTotals(sample);
        }
    }

    public void Resize(int capacity)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));

        lock (_sync)
        {
            if (capacity == Capacity)
                return;

            var resizedSamples = new ProbeSample?[capacity];
            var retainedCount = Math.Min(_count, capacity);
            var skip = _count - retainedCount;
            _successfulCount = 0;
            _latencyCount = 0;
            _totalLatency = 0;

            for (var i = 0; i < retainedCount; i++)
            {
                var sample = _samples[(_start + skip + i) % Capacity]!;
                resizedSamples[i] = sample;
                AddToTotals(sample);
            }

            _samples = resizedSamples;
            Capacity = capacity;
            _start = 0;
            _count = retainedCount;
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            Array.Clear(_samples);
            _start = 0;
            _count = 0;
            _successfulCount = 0;
            _latencyCount = 0;
            _totalLatency = 0;
        }
    }

    public ProbeSample[] GetLatest(int maximumCount)
    {
        if (maximumCount <= 0)
            return Array.Empty<ProbeSample>();

        lock (_sync)
        {
            var take = Math.Min(maximumCount, _count);
            var result = new ProbeSample[take];
            var skip = _count - take;

            for (var i = 0; i < take; i++)
                result[i] = _samples[(_start + skip + i) % Capacity]!;

            return result;
        }
    }

    public ProbeHistoryStatistics GetStatistics()
    {
        lock (_sync)
        {
            var duration = _count > 0
                ? _samples[(_start + _count - 1) % Capacity]!.Timestamp - _samples[_start]!.Timestamp
                : TimeSpan.Zero;

            return new ProbeHistoryStatistics(
                Capacity,
                _count,
                _successfulCount,
                _latencyCount > 0 ? _totalLatency / _latencyCount : 0,
                _count > 0 ? (_count - _successfulCount) * 100.0 / _count : 0,
                duration);
        }
    }

    public IEnumerator<ProbeSample> GetEnumerator() => ((IEnumerable<ProbeSample>)GetLatest(Count)).GetEnumerator();

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

    private void AddToTotals(ProbeSample sample)
    {
        if (!sample.IsSuccess)
            return;

        _successfulCount++;

        if (sample.LatencyMilliseconds.HasValue)
        {
            _latencyCount++;
            _totalLatency += sample.LatencyMilliseconds.Value;
        }
    }

    private void RemoveFromTotals(ProbeSample sample)
    {
        if (!sample.IsSuccess)
            return;

        _successfulCount--;

        if (sample.LatencyMilliseconds.HasValue)
        {
            _latencyCount--;
            _totalLatency -= sample.LatencyMilliseconds.Value;
        }
    }
}
