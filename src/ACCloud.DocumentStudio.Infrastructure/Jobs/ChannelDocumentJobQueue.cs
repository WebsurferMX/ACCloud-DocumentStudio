using System.Threading.Channels;
using ACCloud.DocumentStudio.Application.Jobs;
using Microsoft.Extensions.Options;

namespace ACCloud.DocumentStudio.Infrastructure.Jobs;

/// <summary>
/// Cola en memoria con capacidad fija. Sirve para una sola instancia de la API;
/// con varias habrá que cambiarla por un servicio de colas.
/// </summary>
public sealed class ChannelDocumentJobQueue : IDocumentJobQueue
{
    private readonly Channel<DocumentJobWorkItem> _channel;

    public ChannelDocumentJobQueue(IOptions<JobOptions> options)
    {
        _channel = Channel.CreateBounded<DocumentJobWorkItem>(new BoundedChannelOptions(Math.Max(1, options.Value.QueueCapacity))
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = false,
            SingleWriter = false
        });
    }

    public ChannelReader<DocumentJobWorkItem> Reader => _channel.Reader;

    public bool TryEnqueue(DocumentJobWorkItem item) => _channel.Writer.TryWrite(item);
}
