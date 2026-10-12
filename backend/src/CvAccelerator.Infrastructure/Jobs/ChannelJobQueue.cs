using System.Threading.Channels;
using CvAccelerator.Core.Jobs;
using Microsoft.Extensions.Options;

namespace CvAccelerator.Infrastructure.Jobs;

/// <summary>Bounded in-process queue: when <see cref="JobsOptions.QueueCapacity"/> is reached, enqueueing fails.</summary>
public sealed class ChannelJobQueue : IJobQueue
{
    private readonly Channel<JobId> _channel;

    public ChannelJobQueue(IOptions<JobsOptions> options)
    {
        _channel = Channel.CreateBounded<JobId>(new BoundedChannelOptions(options.Value.QueueCapacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = false,
        });
    }

    public bool TryEnqueue(JobId id) => _channel.Writer.TryWrite(id);

    public IAsyncEnumerable<JobId> DequeueAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
