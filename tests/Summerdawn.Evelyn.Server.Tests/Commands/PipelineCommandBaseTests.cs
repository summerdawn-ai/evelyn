using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests.Commands;

public sealed class PipelineCommandBaseTests
{
    [Fact]
    public void GetRepeatInterval_WhenNoOptionsAreSpecified_UsesDefaultInterval()
    {
        var command = new PipelineCommandProbe();

        Assert.Equal(TimeSpan.FromMinutes(15), command.RepeatInterval);
    }

    [Fact]
    public void GetRepeatInterval_WhenOnceIsSpecified_ReturnsNull()
    {
        var command = new PipelineCommandProbe { Once = true };

        Assert.Null(command.RepeatInterval);
    }

    [Fact]
    public void GetRepeatInterval_WhenCustomIntervalIsSpecified_UsesCustomInterval()
    {
        var command = new PipelineCommandProbe { Interval = "PT30M" };

        Assert.Equal(TimeSpan.FromMinutes(30), command.RepeatInterval);
    }

    private sealed class PipelineCommandProbe : PipelineCommandBase
    {
        public TimeSpan? RepeatInterval => GetRepeatInterval();
    }
}
