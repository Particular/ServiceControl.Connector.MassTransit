using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class | AttributeTargets.Assembly)]
public class ConnectorImageTestAttribute : Attribute, IApplyToContext
{
    public const string EnvironmentVariableName = "ConnectorImage";

    public static string Image => Environment.GetEnvironmentVariable(EnvironmentVariableName)
        ?? throw new InvalidOperationException($"The environment variable {EnvironmentVariableName} is not set");

    public void ApplyToContext(TestExecutionContext context)
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariableName)))
        {
            // In the CI job that sets up RabbitMQ the image must be there, so don't let a missing build step skip the tests
            if (Environment.GetEnvironmentVariable("CI") == "true"
                && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RabbitMQTransport_ConnectionString")))
            {
                Assert.Fail($"The environment variable {EnvironmentVariableName} is not set. The CI job that sets up RabbitMQ must build the connector image and set it.");
            }

            Assert.Ignore($"Ignoring because environment variable {EnvironmentVariableName} is not available. Set it to the name of a locally built connector image.");
        }
    }
}
