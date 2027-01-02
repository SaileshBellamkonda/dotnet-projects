// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>The commands the step runs, without an engine.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerCommandTests
{
	private const string ENDPOINT = "tcp://127.0.0.1:2375";

	private static ContainerStepsHost Host(FakeCli cli, string secret = ContainerStepsHost.SECRET, string endpoint = ENDPOINT)
		=> new(
			options => options.Endpoint = new Uri(endpoint),
			secret: secret,
			engines: new ContainerEngines { Runtime = variables => DockerRuntime.Create(cli, variables) });

	[Fact]
	public async Task ASecret_IsOnNoCommandLine_AndInNoLog()
	{
		FakeCli cli = new();
		using ContainerStepsHost host = Host(cli);

		_ = await host.RunAsync();

		Assert.DoesNotContain(cli.Commands, static command => command.Arguments.Any(static argument => argument.Contains(ContainerStepsHost.SECRET, StringComparison.Ordinal)));
		Assert.Equal($"API_TOKEN={ContainerStepsHost.SECRET}\n", Assert.Single(cli.EnvironmentFiles));
		Assert.DoesNotContain(ContainerStepsHost.SECRET, string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
		IReadOnlyList<string> create = cli.Arguments("create");
		Assert.False(File.Exists(create[create.ToList().IndexOf("--env-file") + 1]));
	}

	[Fact]
	public async Task ASecretOfSeveralLines_GoesByTheEnvironmentOfTheCommand()
	{
		const string SECRET = "first-line-of-key\nsecond-line-of-key";
		FakeCli cli = new();
		using ContainerStepsHost host = Host(cli, SECRET);

		_ = await host.RunAsync();

		Assert.DoesNotContain(cli.Commands, static command => command.Arguments.Any(static argument => argument.Contains("line-of-key", StringComparison.Ordinal)));
		CliCommand create = Assert.Single(cli.Commands, static command => command.Arguments[0] == "create");
		Assert.Equal(SECRET, create.Environment!["API_TOKEN"]);
	}

	[Fact]
	public async Task TheContainer_IsCreated_WithEveryLimit()
	{
		FakeCli cli = new();
		using ContainerStepsHost host = Host(cli);

		_ = await host.RunAsync();

		string line = string.Join(' ', cli.Arguments("create"));
		Assert.StartsWith("create --pull never --name gb-run-", line, StringComparison.Ordinal);
		foreach (string option in (string[])
			[
				"--cap-drop ALL", "--security-opt no-new-privileges", "--network none", "--memory 536870912", "--memory-swap 536870912",
				"--cpus 1 ", "--pids-limit 256", "--log-driver json-file", "--log-opt max-file=2", "--log-opt max-size=10485760",
			])
		{
			Assert.Contains(option, line, StringComparison.Ordinal);
		}

		foreach (string option in (string[])["--privileged", "--cap-add", "--volume", "--mount", "--publish", "--pid ", "--user", "--entrypoint"])
		{
			Assert.DoesNotContain(option, line, StringComparison.Ordinal);
		}

		Assert.Equal(["rm", "--force", "--volumes", "0123abcd"], cli.Arguments("rm"));
	}

	[Theory]
	[InlineData(ENDPOINT, ENDPOINT)]
	[InlineData("http://127.0.0.1:2375", ENDPOINT)]
	[InlineData("tcp://[::1]:2375", "tcp://[::1]:2375")]
	[InlineData("unix:///run/user/1000/docker.sock", "unix:///run/user/1000/docker.sock")]
	public async Task EveryCommand_GetsTheAddressThatWasJudged_AndAConfigurationOfItsOwn(string endpoint, string used)
	{
		FakeCli cli = new();
		using ContainerStepsHost host = Host(cli, endpoint: endpoint);

		_ = await host.RunAsync();

		Assert.NotEmpty(cli.Commands);
		Assert.All(cli.Commands, command =>
		{
			Assert.Equal(used, command.Environment!["DOCKER_HOST"]);
			// A folder of the host that does not exist, so neither empty nor the configuration of the user
			Assert.StartsWith(AppContext.BaseDirectory, command.Environment["DOCKER_CONFIG"], StringComparison.Ordinal);
			Assert.False(Directory.Exists(command.Environment["DOCKER_CONFIG"]));
			Assert.Equal(string.Empty, command.Environment["DOCKER_CONTEXT"]);
			Assert.Equal(string.Empty, command.Environment["DOCKER_TLS_VERIFY"]);
		});
	}

	[Fact]
	public async Task ASecretSplitByTheOtherStream_NeverComesBack()
	{
		FakeCli cli = new()
		{
			Logs = static (output, error) =>
			{
				output.Write(Encoding.UTF8.GetBytes("out " + ContainerStepsHost.SECRET[..6]));
				error.Write("err\n"u8);
				output.Write(Encoding.UTF8.GetBytes(ContainerStepsHost.SECRET[6..] + "\n"));
				return 0;
			},
		};
		using ContainerStepsHost host = Host(cli);

		ContainerRunResultV1 result = await host.RunAsync();

		Assert.Equal(("out [redacted]\nerr\n", false), (result.Logs, result.Truncated));
	}

	[Fact]
	public async Task LongOutput_KeepsItsEnd_AcrossBothStreams()
	{
		FakeCli cli = new()
		{
			Logs = static (output, error) =>
			{
				output.Write(Encoding.UTF8.GetBytes(new string('a', 100_000)));
				error.Write(Encoding.UTF8.GetBytes("bbbb"));
				return 0;
			},
		};
		using ContainerStepsHost host = new(
			static options =>
			{
				options.Endpoint = new Uri(ENDPOINT);
				options.MaxLogLength = 10;
			},
			engines: new ContainerEngines { Runtime = variables => DockerRuntime.Create(cli, variables) });

		ContainerRunResultV1 result = await host.RunAsync();

		Assert.Equal(("aaaaaabbbb", true), (result.Logs, result.Truncated));
	}

	[Theory]
	[InlineData("Your kernel does not support pids limit capabilities or the cgroup is not mounted. PIDs limit discarded.", "HostConfig.PidsLimit")]
	[InlineData("Your kernel does not support swap limit capabilities or the cgroup is not mounted. Memory limited without swap.", "HostConfig.MemorySwap")]
	public async Task ALimitTheEngineDrops_FailsTheRun_AndLeavesNoContainer(string warning, string setting)
	{
		FakeCli cli = new() { Warnings = $"WARNING: {warning}\n" };
		using ContainerStepsHost host = Host(cli);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Contains(setting, failure.Message, StringComparison.Ordinal);
		Assert.Equal(setting == "HostConfig.MemorySwap", failure.Message.Contains("ContainerStepOptions.AllowSwap", StringComparison.Ordinal));
		Assert.Equal(["rm", "--force", "--volumes", "0123abcd"], cli.Arguments("rm"));
		Assert.DoesNotContain(cli.Commands, static command => command.Arguments[0] == "start");
	}

	[Fact]
	public async Task WithAllowSwap_TheMemoryLimitStays_AndSwapIsNotLimited()
	{
		FakeCli cli = new();
		using ContainerStepsHost host = new(
			static options =>
			{
				options.Endpoint = new Uri(ENDPOINT);
				options.AllowSwap = true;
			},
			engines: new ContainerEngines { Runtime = variables => DockerRuntime.Create(cli, variables) });

		_ = await host.RunAsync();

		string line = string.Join(' ', cli.Arguments("create"));
		Assert.Contains("--memory 536870912 --memory-swap -1 ", line, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AWindowsEngine_WhichCannotIsolateTheContainer_GetsNone()
	{
		FakeCli cli = new() { ServerOs = "windows" };
		using ContainerStepsHost host = Host(cli);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Contains("HostConfig.CapDrop", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(cli.Commands, static command => command.Arguments[0] == "create");
	}

	[Theory]
	[InlineData(3, 100_000, "ok\nbbbbbbb")]
	[InlineData(100_000, 3, "aaaaaaabbb")]
	[InlineData(100_000, 100_000, "aaaaabbbbb")]
	public async Task EachStream_HasItsShareOfTheCut(int outputLength, int errorLength, string expected)
	{
		FakeCli cli = new()
		{
			Logs = (output, error) =>
			{
				output.Write(Encoding.UTF8.GetBytes(outputLength == 3 ? "ok\n" : new string('a', outputLength)));
				error.Write(Encoding.UTF8.GetBytes(new string('b', errorLength)));
				return 0;
			},
		};
		using ContainerStepsHost host = new(
			static options =>
			{
				options.Endpoint = new Uri(ENDPOINT);
				options.MaxLogLength = 10;
			},
			engines: new ContainerEngines { Runtime = variables => DockerRuntime.Create(cli, variables) });

		ContainerRunResultV1 result = await host.RunAsync();

		Assert.Equal((expected, true), (result.Logs, result.Truncated));
	}

	// E2BIG, and ERROR_FILENAME_EXCED_RANGE of Windows
	[Theory]
	[InlineData(7)]
	[InlineData(206)]
	public async Task AnArgumentTheSystemCannotPass_IsNamedAsSuch(int error)
	{
		FakeCli cli = new() { OnCreate = new System.ComponentModel.Win32Exception(error) };
		using ContainerStepsHost host = Host(cli);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Contains("longer than the operating system allows", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("GODEBUG")]
	[InlineData("GOTRACEBACK")]
	[InlineData("http_proxy")]
	[InlineData("NO_PROXY")]
	[InlineData("DOCKER_HOST")]
	[InlineData("BUILDKIT_PROGRESS")]
	[InlineData("LD_PRELOAD")]
	[InlineData("PATH")]
	[InlineData("HOME")]
	[InlineData("SSL_CERT_FILE")]
	public async Task AValueOfSeveralLines_ThatWouldSteerTheCommand_IsRefused(string name)
	{
		FakeCli cli = new();
		using ContainerStepsHost host = Host(cli);
		ContainerRunRequestV1 request = ContainerStepsHost.Request() with { Environment = new Dictionary<string, string> { [name] = "a\nb" } };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(request));

		Assert.Contains("docker command", failure.Message, StringComparison.Ordinal);
		Assert.Empty(cli.Commands);
	}

	[Fact]
	public async Task SuchAName_WithOneLine_GoesIntoTheContainer()
	{
		FakeCli cli = new();
		using ContainerStepsHost host = Host(cli);

		_ = await host.RunAsync(ContainerStepsHost.Request() with { Environment = new Dictionary<string, string> { ["HTTP_PROXY"] = "http://proxy:3128" } });

		Assert.Contains("HTTP_PROXY=http://proxy:3128\n", Assert.Single(cli.EnvironmentFiles), StringComparison.Ordinal);
	}

	[Fact]
	public async Task LogsThatCannotBeRead_DoNotPutTheirEndIntoTheFailure()
	{
		FakeCli cli = new()
		{
			Logs = static (_, error) =>
			{
				// The end of a secret, as a cut standard error can start with it
				error.Write(Encoding.UTF8.GetBytes(ContainerStepsHost.SECRET[4..] + "\nerror: unexpected EOF\n"));
				return 1;
			},
		};
		using ContainerStepsHost host = Host(cli);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync());

		Assert.Contains("logs could not be read", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ContainerStepsHost.SECRET[4..], failure + string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
		Assert.Contains(cli.Commands, static command => command.Arguments[0] == "rm");
	}
}
