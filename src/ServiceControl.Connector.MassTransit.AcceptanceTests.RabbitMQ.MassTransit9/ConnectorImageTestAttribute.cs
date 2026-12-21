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
            Assert.Ignore($"Ignoring because environment variable {EnvironmentVariableName} is not available. Set it to the name of a locally built connector image.");
        }
    }
}
