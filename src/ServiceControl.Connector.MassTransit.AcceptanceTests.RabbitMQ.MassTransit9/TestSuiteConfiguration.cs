[assembly: RabbitMQTest]
[assembly: ConnectorImageTest]

public partial class TestSuiteConfiguration
{
    public IConfigureTransportTestExecution CreateTransportConfiguration() => new ConfigureRabbitMQTransportTestExecution();
    public Task Cleanup() => Task.CompletedTask;
}
