namespace VisualPing.Models;

public interface IProbeHistory : IReadOnlyCollection<ProbeSample>
{
    int Capacity { get; }
    void Add(ProbeSample sample);
    void Resize(int capacity);
    void Clear();
    ProbeSample[] GetLatest(int maximumCount);
    ProbeHistoryStatistics GetStatistics();
}
