using CvAccelerator.Core.Jobs;
using CvAccelerator.Infrastructure.Jobs;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Tests.Jobs;

public sealed class ChannelJobQueueTests
{
    [Fact]
    public async Task Overflow_RejectsEnqueue_DequeueKeepsOrder()
    {
        var queue = new ChannelJobQueue(Options.Create(new JobsOptions { QueueCapacity = 2 }));
        var a = JobId.New();
        var b = JobId.New();

        queue.TryEnqueue(a).ShouldBeTrue();
        queue.TryEnqueue(b).ShouldBeTrue();
        queue.TryEnqueue(JobId.New()).ShouldBeFalse();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var received = new List<JobId>();
        await foreach (var id in queue.DequeueAllAsync(cts.Token))
        {
            received.Add(id);
            if (received.Count == 2)
                break;
        }

        received.ShouldBe([a, b]);
        queue.TryEnqueue(JobId.New()).ShouldBeTrue();
    }
}
