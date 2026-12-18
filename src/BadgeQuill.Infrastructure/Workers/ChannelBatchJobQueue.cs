using System.Threading.Channels;
using BadgeQuill.Application.Abstractions;
using BadgeQuill.Core.Options;
using Microsoft.Extensions.Options;

namespace BadgeQuill.Infrastructure.Workers;

public sealed class ChannelBatchJobQueue : IBatchJobQueue
{
    private readonly Channel<BatchJobMessage> _channel;

    public ChannelBatchJobQueue(IOptions<WorkerOptions> options)
    {
        var capacity = options.Value.BatchChannelCapacity > 0 ? options.Value.BatchChannelCapacity : 100;
        _channel = Channel.CreateBounded<BatchJobMessage>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false
        });
    }

    public ValueTask EnqueueAsync(BatchJobMessage job, CancellationToken cancellationToken = default)
        => _channel.Writer.WriteAsync(job, cancellationToken);

    public ValueTask<BatchJobMessage> DequeueAsync(CancellationToken cancellationToken)
        => _channel.Reader.ReadAsync(cancellationToken);
}
