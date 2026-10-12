namespace CvAccelerator.Core.Jobs;

public readonly record struct JobId(Guid Value)
{
    public static JobId New() => new(Guid.NewGuid());

    public static bool TryParse(string? s, out JobId id)
    {
        if (Guid.TryParse(s, out var value))
        {
            id = new JobId(value);
            return true;
        }

        id = default;
        return false;
    }

    public override string ToString() => Value.ToString("N");
}
