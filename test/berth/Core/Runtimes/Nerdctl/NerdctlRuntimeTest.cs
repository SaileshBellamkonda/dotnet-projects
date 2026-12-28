#nullable enable

using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Clients;
using GoldBull.Berth.Containers;
using GoldBull.Berth.Runtimes.Cli;
using GoldBull.Berth.Runtimes.Docker;
using GoldBull.Berth.Runtimes.Nerdctl;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Nerdctl;

/// <summary>
/// Covers where <c>nerdctl</c> is driven differently from <c>docker</c>. The messages are written from the sources of
/// <c>nerdctl</c> 2.4.5, not recorded.
/// </summary>
public sealed class NerdctlRuntimeTest
{
	private readonly Fake _nerdctl = new();

	private NerdctlRuntime Runtime() => new(_nerdctl);

	/// <summary>
	/// Networks are given when the container is created, each with a flag of its own.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NetworksAreGivenAtCreation()
	{
		Models.CreateContainerParameters parameters = Create(("first", new Models.EndpointSettings()), ("second", new Models.EndpointSettings()));
		parameters.Cmd = ["--network", "name=kept,alias=x"];

		_ = await Runtime().Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);

		CliCommand command = Assert.Single(_nerdctl.Commands);
		Assert.Equal("nerdctl", command.FileName);
		Assert.Equal(["create", "--pull", "never", "--network", "first", "--network", "second", "alpine", "--network", "name=kept,alias=x"], command.Arguments);
	}

	/// <summary>
	/// The address of the only network goes into flags of the container.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task AddressOfTheOnlyNetworkBecomesFlags()
	{
		Models.CreateContainerParameters parameters = Create(("net", new Models.EndpointSettings { MacAddress = "02:42:ac:11:00:02" }));

		_ = await Runtime().Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);

		Assert.Equal(["create", "--mac-address", "02:42:ac:11:00:02", "--pull", "never", "--network", "net", "alpine"], Assert.Single(_nerdctl.Commands).Arguments);
	}

	/// <summary>
	/// <c>nerdctl</c> has no network aliases.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NetworkAliasThrows()
	{
		Models.CreateContainerParameters parameters = Create(("net", new Models.EndpointSettings { Aliases = ["db"] }));

		RuntimeSettingNotSupportedException exception = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(() => Runtime().Containers.CreateAsync(parameters, TestContext.Current.CancellationToken));

		Assert.Equal("NetworkingConfig.EndpointsConfig.Aliases", exception.Setting.Name);
		Assert.Equal("nerdctl", exception.RuntimeName);
		Assert.Single(Runtime().GetRejectedSettings(parameters));
		Assert.Empty(_nerdctl.Commands);
	}

	/// <summary>
	/// A network cannot be connected after the container exists.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NetworkConnectThrows()
	{
		await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(() => Runtime().Networks.ConnectAsync("net", "id", TestContext.Current.CancellationToken));

		Assert.Empty(_nerdctl.Commands);
	}

	/// <summary>
	/// While host ports are forwarded, a container on its own networks gets the default network at its creation, since it
	/// cannot be connected later. Another runtime connects it afterwards and leaves the creation as it is.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ForwardingNetworkIsGivenAtCreation()
	{
		NerdctlRuntime runtime = Runtime();
		Models.CreateContainerParameters parameters = Create(("net", new Models.EndpointSettings()));
		Models.CreateContainerParameters others = Create(("net", new Models.EndpointSettings()));
		Models.CreateContainerParameters alone = Create();

		DockerContainerOperations.AddForwardingNetwork(parameters, runtime, isPortForwardingRunning: true);
		DockerContainerOperations.AddForwardingNetwork(others, new DockerRuntime(_nerdctl), isPortForwardingRunning: true);
		DockerContainerOperations.AddForwardingNetwork(alone, runtime, isPortForwardingRunning: true);
		_ = await runtime.Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);

		Assert.Equal(["create", "--pull", "never", "--network", "net", "--network", "bridge", "alpine"], Assert.Single(_nerdctl.Commands).Arguments);
		Assert.Equal(["net"], others.NetworkingConfig!.EndpointsConfig!.Keys);
		Assert.Empty(alone.NetworkingConfig!.EndpointsConfig!);
	}

	/// <summary>
	/// The list of networks takes no <c>--no-trunc</c>.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NetworksAreListedWithoutNoTrunc()
	{
		_nerdctl.Output = string.Empty;

		_ = await Runtime().Networks.ListAsync(null, TestContext.Current.CancellationToken);

		Assert.Equal(["network", "ls", "--quiet"], Assert.Single(_nerdctl.Commands).Arguments);
	}

	/// <summary>
	/// A missing network or volume is reported as missing.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingResourcesAreRecognized()
	{
		NerdctlRuntime runtime = Runtime();
		_nerdctl.ExitCode = 1;

		_nerdctl.Error = "time=\"2026-01-01T00:00:00Z\" level=fatal msg=\"1 errors:\\nno network found matching: net\"";
		await Assert.ThrowsAsync<Models.DockerNetworkNotFoundException>(() => runtime.Networks.InspectAsync("net", TestContext.Current.CancellationToken));

		_nerdctl.Error = "time=\"2026-01-01T00:00:00Z\" level=warning msg=\"volume \\\"data\\\": not found\"";
		Models.DockerApiException exception = await Assert.ThrowsAsync<Models.DockerApiException>(() => runtime.Volumes.InspectAsync("data", TestContext.Current.CancellationToken));
		Assert.Equal(global::System.Net.HttpStatusCode.NotFound, exception.StatusCode);
	}

	/// <summary>
	/// A refused exec throws; a command that ran and failed does not.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RefusedExecIsToldFromAFailedCommand()
	{
		NerdctlRuntime runtime = Runtime();
		_nerdctl.ExitCode = 1;
		_nerdctl.Output = string.Empty;

		_nerdctl.Error = "cat: missing\n";
		ExecResult result = await runtime.Containers.ExecAsync("id", ["cat", "missing"], TestContext.Current.CancellationToken);
		Assert.Equal("cat: missing\n", result.Stderr);

		_nerdctl.Error = "time=\"2026-01-01T00:00:00Z\" level=fatal msg=\"container is not running\"\n";
		await Assert.ThrowsAsync<Models.DockerApiException>(() => runtime.Containers.ExecAsync("id", ["true"], TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// The registry credentials are found through <c>DOCKER_CONFIG</c>, and no context is asked for.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PullNamesTheConfigurationFolderByVariable()
	{
		await Runtime().Images.PullAsync(new Models.ImagesCreateParameters { FromImage = "alpine" }, null, null, TestContext.Current.CancellationToken);

		CliCommand command = Assert.Single(_nerdctl.Commands);
		Assert.Equal(["pull", "alpine"], command.Arguments);
		Assert.Equal(["DOCKER_CONFIG"], command.Environment!.Keys);
	}

	/// <summary>
	/// The build context is unpacked into a folder, which is gone after the build.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task BuildContextIsAFolder()
	{
		using MemoryStream context = new();

		TarWriter writer = new(context, leaveOpen: true);

		await using (writer.ConfigureAwait(true))
		{
			using MemoryStream content = new(Encoding.UTF8.GetBytes("FROM scratch\n"));
			await writer.WriteEntryAsync(new PaxTarEntry(TarEntryType.RegularFile, "Dockerfile") { DataStream = content }, TestContext.Current.CancellationToken);
		}

		context.Position = 0;
		Models.ImageBuildParameters parameters = new() { Dockerfile = "Dockerfile", Tags = ["a:1"] };

		await Runtime().Images.BuildAsync(new ImageBuildRequest(parameters, context), null, TestContext.Current.CancellationToken);

		CliCommand command = Assert.Single(_nerdctl.Commands);
		string folder = command.Arguments[^1];
		Assert.DoesNotContain("--load", command.Arguments);
		Assert.Contains(Path.Combine(folder, "Dockerfile"), command.Arguments);
		Assert.Equal(["Dockerfile"], _nerdctl.ContextFiles);
		Assert.False(Directory.Exists(folder));
	}

	/// <summary>
	/// The default registry is named when <c>nerdctl</c> names none, and there is no engine socket.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task InfoNamesTheDefaultRegistry()
	{
		_nerdctl.Output = "{}";

		Models.SystemInfoResponse info = await Runtime().System.GetInfoAsync(TestContext.Current.CancellationToken);

		Assert.Equal("https://index.docker.io/v1/", info.IndexServerAddress);
		Assert.Null(Runtime().EngineEndpoint);
		Assert.False(Runtime().Capabilities.HasFlag(RuntimeCapabilities.EngineSocket));
	}

	/// <summary>
	/// The line nerdctl adds to the error output of a failed command is taken off again.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ExecKeepsTheErrorOutputOfTheCommand()
	{
		// nerdctl itself exits with 1 whatever the command in the container exited with.
		_nerdctl.ExitCode = 1;
		_nerdctl.Output = string.Empty;
		NerdctlRuntime runtime = Runtime();

		_nerdctl.Error = "err\ntime=\"2026-01-01T00:00:00Z\" level=fatal msg=\"exec failed with exit code 255\"\n";
		Assert.Equal("err\n", (await runtime.Containers.ExecAsync("id", ["x"], TestContext.Current.CancellationToken)).Stderr);

		_nerdctl.Error = "time=\"2026-01-01T00:00:00Z\" level=fatal msg=\"exec failed with exit code 255\"\n";
		Assert.Equal(255, (await runtime.Containers.ExecAsync("id", ["x"], TestContext.Current.CancellationToken)).ExitCode);
	}

	/// <summary>
	/// A missing file of a copy is reported as not found.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingFileOfACopyIsNotFound()
	{
		_nerdctl.ExitCode = 1;
		_nerdctl.Error = "time=\"2026-01-01T00:00:00Z\" level=fatal msg=\"unable to copy: source does not exist\"";

		Models.DockerApiException exception = await Assert.ThrowsAsync<Models.DockerApiException>(() => Runtime().Containers.CopyFromAsync("id", "/no such", TestContext.Current.CancellationToken));

		Assert.Equal(global::System.Net.HttpStatusCode.NotFound, exception.StatusCode);
	}

	/// <summary>
	/// A stopped container that removes itself is removed, which nerdctl leaves undone.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task StopRemovesAContainerWithAutoRemove()
	{
		NerdctlRuntime runtime = Runtime();

		_nerdctl.Output = "false\n";
		await runtime.Containers.StopAsync("kept", TestContext.Current.CancellationToken);
		_nerdctl.Output = "true\n";
		await runtime.Containers.StopAsync("gone", TestContext.Current.CancellationToken);

		Assert.Equal(["stop", "container", "stop", "container", "rm"], _nerdctl.Commands.Select(static command => command.Arguments[0]));
	}

	/// <summary>
	/// Lines of the logs before a time with a fraction are left out, although nerdctl applies whole seconds only.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task LogTimesKeepTheirFractions()
	{
		_nerdctl.Output = "1970-01-01T00:00:10.2Z old\n1970-01-01T00:00:10.8Z new\n";
		using MemoryStream output = new();
		ContainerLogsRequest request = new() { Since = DateTimeOffset.UnixEpoch.AddSeconds(10.5) };

		await Runtime().Containers.ReadLogsAsync("id", request, output, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal("new\n", Encoding.UTF8.GetString(output.ToArray()));
		Assert.Equal(["logs", "--timestamps", "--since", "10", "id"], Assert.Single(_nerdctl.Commands).Arguments);
	}

	/// <summary>
	/// A line the container wrote in pieces has one timestamp, and a time the container wrote itself stays.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task TimestampsInsideALineAreTakenOut()
	{
		_nerdctl.Output = "1970-01-01T00:00:10.2Z Authorization: Basic 1970-01-01T00:00:10.3Z dXNlcg== at 1970-01-01T00:00:09Z \n";
		using MemoryStream output = new();
		ContainerLogsRequest request = new() { Timestamps = true };

		await Runtime().Containers.ReadLogsAsync("id", request, output, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal("1970-01-01T00:00:10.2Z Authorization: Basic dXNlcg== at 1970-01-01T00:00:09Z \n", Encoding.UTF8.GetString(output.ToArray()));
	}

	/// <summary>
	/// Two copies for one container do not run at the same time.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CopiesIntoOneContainerTakeTurns()
	{
		NerdctlRuntime runtime = Runtime();
		using MemoryStream first = new();
		using MemoryStream second = new();

		await Task.WhenAll(
			runtime.Containers.CopyToAsync("id", "/a", first, TestContext.Current.CancellationToken),
			runtime.Containers.CopyToAsync("id", "/b", second, TestContext.Current.CancellationToken));

		Assert.Equal(1, _nerdctl.MostAtOnce);
	}

	/// <summary>
	/// A port published without a host port gets one; <c>nerdctl</c> would give the same one to every container that is
	/// not started yet. What the command of the container takes stays as it is.
	/// </summary>
	/// <param name="published">The value of <c>--publish</c>.</param>
	/// <param name="expected">What <c>nerdctl</c> gets.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("5432", "40000:5432")]
	[InlineData("5432/tcp", "40000:5432/tcp")]
	[InlineData("53/udp", "40001:53/udp")]
	[InlineData("127.0.0.1::5432", "127.0.0.1:40000:5432")]
	[InlineData("[::1]::5432/tcp", "[::1]:40000:5432/tcp")]
	[InlineData("8080:80", "8080:80")]
	[InlineData("127.0.0.1:8080:80/tcp", "127.0.0.1:8080:80/tcp")]
	[InlineData("5000-5001", "5000-5001")]
	[InlineData("9899/sctp", "9899/sctp")]
	public async Task PortWithoutHostPortGetsOne(string published, string expected)
	{
		NerdctlRunner runner = new(_nerdctl, static protocol => protocol == ProtocolType.Udp ? 40001 : 40000);
		CliCommand command = new("docker", ["create", "--rm", "--publish", published, "alpine", "--publish", "80"]);

		_ = await runner.RunAsync(command, Stream.Null, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal(["create", "--rm", "--publish", expected, "alpine", "--publish", "80"], Assert.Single(_nerdctl.Commands).Arguments);
	}

	/// <summary>
	/// Containers created one after another, none of them started, publish a port under different host ports.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ContainersThatAreNotStartedGetDifferentHostPorts()
	{
		NerdctlRuntime runtime = Runtime();

		for (int i = 0; i < 20; i++)
		{
			Models.CreateContainerParameters parameters = new()
			{
				Image = "alpine",
				HostConfig = new Models.HostConfig
				{
					PortBindings = new Dictionary<string, IList<Models.PortBinding>> { ["5432/tcp"] = [] },
				},
			};

			_ = await runtime.Containers.CreateAsync(parameters, TestContext.Current.CancellationToken);
		}

		string[] published = [.. _nerdctl.Commands.Select(static command => command.Arguments[command.Arguments.ToList().IndexOf("--publish") + 1])];

		Assert.All(published, static value => Assert.EndsWith(":5432/tcp", value, StringComparison.Ordinal));
		Assert.Equal(published.Length, published.Distinct(StringComparer.Ordinal).Count());
	}

	private static Models.CreateContainerParameters Create(params (string Network, Models.EndpointSettings Endpoint)[] networks)
		=> new()
		{
			Image = "alpine",
			NetworkingConfig = new Models.NetworkingConfig
			{
				EndpointsConfig = networks.ToDictionary(static network => network.Network, static network => network.Endpoint),
			},
		};

	/// <summary>
	/// The output of an attached start comes from the log of the container, which is complete when it ends.
	/// </summary>
	/// <param name="before">The state and the end of the container before the start.</param>
	/// <param name="logs">The options of <c>logs</c> between <c>--follow</c> and the id.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("created 0001-01-01T00:00:00Z", "")]
	[InlineData("running 0001-01-01T00:00:00Z", "--tail 0")]
	[InlineData("exited 2026-01-01T00:00:00Z", "--since 1767225600")]
	public async Task AnAttachedStartFollowsTheLog(string before, string logs)
	{
		_nerdctl.Output = before;

		_ = await new NerdctlRunner(_nerdctl, static _ => 40000).RunAsync(new CliCommand("docker", ["start", "--attach", "id"]), Stream.Null, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal(["container", "start", "logs"], _nerdctl.Commands.Select(static command => command.Arguments[0]));
		Assert.Equal(["start", "id"], _nerdctl.Commands[1].Arguments);
		string followed = string.Join(' ', _nerdctl.Commands[2].Arguments.Where(static argument => argument != "--timestamps"));
		Assert.Equal(string.Join(' ', new[] { "logs", "--follow", logs, "id" }.Where(static part => part.Length > 0)), followed);
	}

	/// <summary>
	/// A start that fails is not followed by its log.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task AFailedAttachedStartKeepsItsExitCode()
	{
		_nerdctl.ExitCode = 1;

		int exitCode = await new NerdctlRunner(_nerdctl, static _ => 40000).RunAsync(new CliCommand("docker", ["start", "--attach", "id"]), Stream.Null, Stream.Null, TestContext.Current.CancellationToken);

		Assert.Equal(1, exitCode);
		Assert.DoesNotContain(_nerdctl.Commands, static command => command.Arguments[0] == "logs");
	}

	private sealed class Fake : ICliRunner
	{
		public List<CliCommand> Commands { get; } = [];

		public List<string> ContextFiles { get; } = [];

		public int ExitCode { get; set; }

		public string Output { get; set; } = "0123456789abcdef\n";

		public string Error { get; set; } = string.Empty;

		private int _running;

		public int MostAtOnce { get; private set; }

		public async Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default)
		{
			Commands.Add(command);

			if (command.Arguments[0] == "cp")
			{
				MostAtOnce = Math.Max(MostAtOnce, Interlocked.Increment(ref _running));

				await Task.Delay(50, cancellationToken)
					.ConfigureAwait(false);

				_ = Interlocked.Decrement(ref _running);
			}

			if (command.Arguments[0] == "build")
			{
				ContextFiles.AddRange(Directory.GetFiles(command.Arguments[^1]).Select(static file => Path.GetFileName(file)));
			}

			await standardOutput.WriteAsync(Encoding.UTF8.GetBytes(Output), cancellationToken)
				.ConfigureAwait(false);

			await standardError.WriteAsync(Encoding.UTF8.GetBytes(Error), cancellationToken)
				.ConfigureAwait(false);

			return ExitCode;
		}
	}
}
