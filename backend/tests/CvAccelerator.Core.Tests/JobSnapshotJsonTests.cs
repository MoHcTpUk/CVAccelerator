using System.Text.Json;
using CvAccelerator.Core.Cv;
using CvAccelerator.Core.Jobs;
using Xunit;

namespace CvAccelerator.Core.Tests;

public sealed class JobSnapshotJsonTests
{
    [Fact]
    public void Job_saved_with_review_requested_at_reads_it_as_paused_at()
    {
        var pausedAt = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var snapshot = Snapshot() with { PausedAt = pausedAt };
        var json = JsonSerializer.Serialize(snapshot, CvJson.Options).Replace("\"pausedAt\"", "\"reviewRequestedAt\"", StringComparison.Ordinal);

        var restored = JsonSerializer.Deserialize<JobSnapshot>(json, CvJson.Options)!;

        Assert.Equal(pausedAt, restored.PausedAt);
    }

    [Fact]
    public void Old_name_is_not_written()
    {
        var json = JsonSerializer.Serialize(Snapshot() with { PausedAt = DateTimeOffset.UnixEpoch }, CvJson.Options);

        Assert.Contains("\"pausedAt\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("reviewRequestedAt", json, StringComparison.Ordinal);
    }

    private static JobSnapshot Snapshot() => JobSnapshot.CreateQueued(
        JobId.New(),
        new AdaptationRequest("vacancy", new CvDocument(), "fake", null, "m"),
        ["review"],
        DateTimeOffset.UnixEpoch);
}
