using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

static class RabbitMQQueues
{
    static readonly ConnectionFactory ConnectionFactory = new()
    {
        HostName = "localhost",
        UserName = "guest",
        Password = "guest"
    };

    public static async Task<bool> Exists(string queue, CancellationToken cancellationToken = default)
    {
        await using var connection = await ConnectionFactory.CreateConnectionAsync("Test Queue Checker", cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        try
        {
            await channel.QueueDeclarePassiveAsync(queue, cancellationToken);
            return true;
        }
        catch (OperationInterruptedException)
        {
            return false;
        }
    }

    public static async Task Delete(IReadOnlyCollection<string> queues, CancellationToken cancellationToken = default)
    {
        await using var connection = await ConnectionFactory.CreateConnectionAsync("Test Queue Purger", cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        foreach (var queue in queues)
        {
            try
            {
                await channel.QueueDeleteAsync(queue, false, false, cancellationToken: cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                Console.WriteLine("Unable to clear queue {0}: {1}", queue, ex);
            }
        }
    }
}
