namespace BuildingBlocks.Correlation;

public static class CorrelationId
{
    public const string HeaderName = "X-Correlation-Id";

    public static string New() => $"corr-{Guid.NewGuid():N}";
}
