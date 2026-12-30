namespace GoldBull.Berth.Unit.Configurations;

public sealed class DockerVariablesTest
{
	[Fact]
	public void PrefixedVariablesBecomeDockerVariables()
	{
		Dictionary<string, string?> environment = new()
		{
			["DOCKER_HOST"] = "tcp://docker:2375",
			["GB_BERTH_DOCKER_HOST"] = "tcp://berth:2375",
			["GB_BERTH_DOCKER_BUILDKIT"] = "1",
		};

		DockerVariables.Translate(environment);

		Assert.Equal("tcp://berth:2375", environment["DOCKER_HOST"]);
		Assert.Equal("1", environment["DOCKER_BUILDKIT"]);
	}

	// The socket override is Berth's own setting: it stays, becomes no Docker variable and keeps its value when read.
	[Fact]
	public void SocketOverrideStaysABerthSetting()
	{
		Dictionary<string, string?> environment = new() { ["GB_BERTH_DOCKER_SOCKET_OVERRIDE"] = "/var/run/other.sock" };

		DockerVariables.Translate(environment);

		Assert.Equal(["GB_BERTH_DOCKER_SOCKET_OVERRIDE"], environment.Keys);
		Assert.Equal("/var/run/other.sock", DockerVariables.Read("GB_BERTH_DOCKER_SOCKET_OVERRIDE", name => environment.GetValueOrDefault(name)));
	}

	// An empty value sets nothing and the other settings are not Docker's.
	[Theory]
	[InlineData("GB_BERTH_DOCKER_HOST", "")]
	[InlineData("GB_BERTH_RUNTIME", "docker")]
	public void OtherVariablesSetNothing(string name, string value)
	{
		Dictionary<string, string?> environment = new() { [name] = value };

		DockerVariables.Translate(environment);

		Assert.Equal([name], environment.Keys);
	}

	[Theory]
	[InlineData("tcp://berth:2375", "tcp://berth:2375")]
	[InlineData("", "tcp://docker:2375")]
	[InlineData(null, "tcp://docker:2375")]
	public void ReadPrefersThePrefixedVariable(string? prefixed, string expected)
	{
		Dictionary<string, string?> environment = new() { ["DOCKER_HOST"] = "tcp://docker:2375", ["GB_BERTH_DOCKER_HOST"] = prefixed };

		Assert.Equal(expected, DockerVariables.Read("DOCKER_HOST", name => environment.GetValueOrDefault(name)));
	}
}
