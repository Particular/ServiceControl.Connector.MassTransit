using System.Diagnostics;
using NServiceBus.AcceptanceTesting;
using NServiceBus.AcceptanceTesting.Support;
using NUnit.Framework;

/// <summary>
/// Runs the connector from its container image, so that it uses the MassTransit version it ships with
/// instead of the one used by the endpoints in the test process.
/// </summary>
public class ConnectorContainerComponent(string name, string errorQueue, string returnQueue, string[] queueNamesToMonitor, string? serviceControlQueue) : IComponentBehavior
{
    public Task<ComponentRunner> CreateRunner(RunDescriptor run) =>
        Task.FromResult<ComponentRunner>(new Runner(name, errorQueue, returnQueue, queueNamesToMonitor, serviceControlQueue ?? "Particular.ServiceControl"));

    class Runner(string name, string errorQueue, string returnQueue, string[] queueNamesToMonitor, string serviceControlQueue) : ComponentRunner
    {
        public override string Name { get; } = name;

        public override Task Start(CancellationToken cancellationToken = default)
        {
            queuesFile = Path.GetTempFileName();
            File.WriteAllLines(queuesFile, queueNamesToMonitor);
            if (!OperatingSystem.IsWindows())
            {
                // Temp files are only readable by their owner, and the connector runs as a different, non-root user in the container
                File.SetUnixFileMode(queuesFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            }

            // MassTransit creates its error queues on the first failure. The connector only looks for new queues every
            // minute, so start it once the queues exist instead of slowing the tests down. The other components start after
            // this one, so don't block their start.
            startTask = StartWhenQueuesExist(stopTokenSource.Token);

            return Task.CompletedTask;
        }

        async Task StartWhenQueuesExist(CancellationToken cancellationToken)
        {
            foreach (var queue in queueNamesToMonitor)
            {
                while (!await RabbitMQQueues.Exists(queue, cancellationToken))
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
                }
            }

            await Docker(
            [
                "run", "--detach",
                "--name", containerName,
                // Reaches the RabbitMQ broker the tests use, on the Docker host
                "--add-host", "host.docker.internal:host-gateway",
                "--env", "TRANSPORT_TYPE=RabbitMQ",
                "--env", "CONNECTION_STRING=host=host.docker.internal",
                "--env", "RABBITMQ_MANAGEMENT_API_URL=http://host.docker.internal:15672",
                "--env", "RABBITMQ_MANAGEMENT_API_USERNAME=guest",
                "--env", "RABBITMQ_MANAGEMENT_API_PASSWORD=guest",
                "--env", "RABBITMQ_QUEUE_TYPE=Quorum",
                "--env", $"ERROR_QUEUE={errorQueue}",
                "--env", $"RETURN_QUEUE={returnQueue}",
                "--env", $"SERVICECONTROL_QUEUE={serviceControlQueue}",
                "--volume", $"{queuesFile}:/app/queues.txt:ro",
                ConnectorImageTestAttribute.Image
            ], cancellationToken);

            containerStarted = true;
        }

        public override async Task Stop(CancellationToken cancellationToken = default)
        {
            await stopTokenSource.CancelAsync();

            try
            {
                if (startTask != null)
                {
                    await startTask;
                }
            }
            catch (OperationCanceledException) when (stopTokenSource.IsCancellationRequested)
            {
                TestContext.Out.WriteLine($"The connector container was not started: the queues to monitor were not created");
            }
            finally
            {
                if (containerStarted)
                {
                    var logs = await Docker(["logs", containerName], cancellationToken);
                    await TestContext.Out.WriteLineAsync($"--- Connector container logs ---{Environment.NewLine}{logs}--- End connector container logs ---");
                    await Docker(["rm", "--force", containerName], cancellationToken);
                }

                if (queuesFile != null)
                {
                    File.Delete(queuesFile);
                }

                await RabbitMQQueues.Delete([errorQueue, serviceControlQueue, returnQueue, $"{returnQueue}.poison", .. queueNamesToMonitor], cancellationToken);

                stopTokenSource.Dispose();
            }
        }

        static async Task<string> Docker(string[] arguments, CancellationToken cancellationToken)
        {
            var startInfo = new ProcessStartInfo("docker")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };

            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Unable to start docker");

            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException($"docker {arguments[0]} failed with exit code {process.ExitCode}: {await error}");
            }

            // Container logs go to both streams
            return await output + await error;
        }

        readonly string containerName = $"connector-test-{Guid.NewGuid():N}";
        readonly CancellationTokenSource stopTokenSource = new();
        string? queuesFile;
        Task? startTask;
        bool containerStarted;
    }
}

public static class ConnectorComponentExtensions
{
    public static IScenarioWithEndpointBehavior<TContext> WithConnector<TContext>(
        this IScenarioWithEndpointBehavior<TContext> scenario,
        string name,
        string errorQueue,
        string returnQueue,
        string[] queueNamesToMonitor,
        string? serviceControlQueue = null)
        where TContext : ScenarioContext =>
        scenario.WithComponent(new ConnectorContainerComponent(name, errorQueue, returnQueue, queueNamesToMonitor, serviceControlQueue));
}
