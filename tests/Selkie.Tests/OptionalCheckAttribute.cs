using Xunit;

namespace Selkie;

internal sealed class OptionalCheckAttribute : FactAttribute
{
    public OptionalCheckAttribute(string variable)
    {
        if (Environment.GetEnvironmentVariable(variable) != "1")
            Skip = $"Set {variable}=1 to run this integration check.";
    }
}
