namespace GoldBull.ContainerRuntimes.Wsl;

/// <summary>
/// Covers making and starting the WSL distribution with a stand-in for <c>wsl.exe</c> and for the publishers. Command forms
/// are those a spike ran on a Windows runner.
/// </summary>
public sealed class WslDistributionTest : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("berth-wsl-test-");

	private readonly Publisher _publisher = new();

	private readonly Dictionary<string, string> _variables = new(StringComparer.Ordinal);

	/// <inheritdoc />
	public void Dispose()
	{
		_publisher.Dispose();
		_folder.Delete(recursive: true);
	}

	/// <summary>
	/// A new distribution is imported from the checked file, gets Docker and starts.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NewDistributionIsImportedAndStarted()
	{
		FakeWsl wsl = new();

		await Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken);

		string import = $"--import berth-test {Path.Combine(_folder.FullName, "berth-test")} {Path.Combine(_folder.FullName, "downloads", "rootfs.tar.gz")} --version 2";
		const string path = "/usr/bin/env PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin";
		Assert.Equal(
			[
				"--list --quiet",
				import,
				path + " which dockerd",
				"/sbin/apk add --no-cache docker docker-cli-buildx",
				"/bin/touch /etc/berth-ready",
				path + " docker version",
				"/bin/sh -c export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin; exec dockerd >>/var/log/dockerd.log 2>&1",
				path + " docker version",
				path + " wslinfo --networking-mode",
			],
			wsl.Commands);
		Assert.Equal(["/rootfs.tar.gz"], _publisher.Requests);
	}

	/// <summary>
	/// A ready distribution whose Docker answers is left as it is; this process only holds it open, once.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RunningDistributionIsReused()
	{
		FakeWsl wsl = new() { Registered = true, Ready = true, DaemonRuns = true };

		WslDistribution distribution = Distribution(wsl);

		await distribution.EnsureStartedAsync(TestContext.Current.CancellationToken);
		await distribution.EnsureStartedAsync(TestContext.Current.CancellationToken);

		Assert.Single(wsl.Commands, command => command == "/bin/sleep infinity");
		Assert.DoesNotContain(wsl.Commands, command => command.StartsWith("--import ", StringComparison.Ordinal) || command.Contains("exec dockerd", StringComparison.Ordinal));
		Assert.Empty(_publisher.Requests);
	}

	/// <summary>
	/// Two that start at once get one distribution and one daemon.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ConcurrentStartsMakeOneDistribution()
	{
		FakeWsl wsl = new();

		await Task.WhenAll(
			Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken),
			Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken));

		Assert.Single(wsl.Commands, command => command.StartsWith("--import ", StringComparison.Ordinal));
		Assert.Single(wsl.Commands, command => command.Contains("exec dockerd", StringComparison.Ordinal));
	}

	/// <summary>
	/// With mirrored networking the two rules are added once Docker answers, each only where it is missing.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MirroredNetworkingGetsTheRules()
	{
		FakeWsl wsl = new() { Registered = true, Ready = true, DaemonRuns = true, NetworkingMode = "mirrored" };

		await Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken);

		const string rule = "PREROUTING -i loopback0 -d 127.0.0.0/8 -m comment --comment berth";
		Assert.Equal(
			"/bin/sh -c export PATH=/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin; set -e; "
				+ $"iptables -w -t raw -C {rule} -j ACCEPT 2>/dev/null || iptables -w -t raw -I {rule} -j ACCEPT; "
				+ $"iptables -w -t nat -C {rule} -j RETURN 2>/dev/null || iptables -w -t nat -I {rule} -j RETURN",
			wsl.Commands[^1]);
	}

	/// <summary>
	/// In any other networking mode, and where WSL cannot tell, no rule is touched.
	/// </summary>
	/// <param name="mode">The answer of <c>wslinfo</c>.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("nat")]
	[InlineData("virtioproxy")]
	[InlineData(null)]
	public async Task OtherNetworkingKeepsTheRules(string? mode)
	{
		FakeWsl wsl = new() { Registered = true, Ready = true, DaemonRuns = true, NetworkingMode = mode };

		await Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken);

		Assert.DoesNotContain(wsl.Commands, command => command.Contains("iptables", StringComparison.Ordinal));
	}

	/// <summary>
	/// Published ports keep the loopback address unless the variable asks for the address of the machine of WSL, and
	/// with mirrored networking also then.
	/// </summary>
	/// <param name="mode">The answer of <c>wslinfo</c>.</param>
	/// <param name="setting">The value of the variable, or <see langword="null" /> when it is not set.</param>
	/// <param name="host">The host that published ports are reached at.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("nat", null, "127.0.0.1")]
	[InlineData("nat", "false", "127.0.0.1")]
	[InlineData("nat", "true", "172.20.1.2")]
	[InlineData(null, "TRUE", "172.20.1.2")]
	[InlineData("mirrored", "true", "127.0.0.1")]
	public async Task PublishedPortsAreNamedAsTheVariableAsks(string? mode, string? setting, string host)
	{
		FakeWsl wsl = new() { Registered = true, Ready = true, DaemonRuns = true, NetworkingMode = mode, Route = "1.1.1.1 via 172.20.0.1 dev eth0  src 172.20.1.2 " };
		if (setting is not null)
		{
			_variables["GB_BERTH_WSL_DIRECT_ADDRESS"] = setting;
		}

		WslDistribution distribution = Distribution(wsl);
		await distribution.EnsureStartedAsync(TestContext.Current.CancellationToken);

		Assert.Equal(host, distribution.PublishedPortHost);
	}

	/// <summary>
	/// A distribution that names no address fails the start, rather than leaving the loopback address in its place.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingAddressOfWslIsReported()
	{
		FakeWsl wsl = new() { Registered = true, Ready = true, DaemonRuns = true, NetworkingMode = "nat", Route = "RTNETLINK answers: Network unreachable" };
		_variables["GB_BERTH_WSL_DIRECT_ADDRESS"] = "true";

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(
			() => Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken));

		Assert.Contains("Network unreachable", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A download with another checksum is refused, removed and not imported.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task WrongChecksumIsRefused()
	{
		FakeWsl wsl = new();
		_publisher.Rootfs = "tampered";

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken));

		Assert.Contains("SHA-256", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(wsl.Commands, command => command.StartsWith("--import ", StringComparison.Ordinal));
		Assert.Empty(Directory.GetFiles(Path.Combine(_folder.FullName, "downloads")));
	}

	/// <summary>
	/// A cached copy is used while it has the checksum and downloaded again when it does not.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task CachedFileIsCheckedAgain()
	{
		await Distribution(new FakeWsl()).EnsureStartedAsync(TestContext.Current.CancellationToken);
		await Distribution(new FakeWsl()).EnsureStartedAsync(TestContext.Current.CancellationToken);
		Assert.Single(_publisher.Requests);

		await File.WriteAllTextAsync(Path.Combine(_folder.FullName, "downloads", "rootfs.tar.gz"), "changed", TestContext.Current.CancellationToken);
		await Distribution(new FakeWsl()).EnsureStartedAsync(TestContext.Current.CancellationToken);

		Assert.Equal(["/rootfs.tar.gz", "/rootfs.tar.gz"], _publisher.Requests);
	}

	/// <summary>
	/// A local root file system that brings Docker needs no download at all.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task LocalRootfsWithDockerDownloadsNothing()
	{
		FakeWsl wsl = new() { RootfsHasDocker = true };
		string local = Path.Combine(_folder.FullName, "export.tar");
		await File.WriteAllTextAsync(local, "export", TestContext.Current.CancellationToken);
		_variables["GB_BERTH_WSL_ROOTFS"] = local;

		await Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken);

		Assert.Contains(wsl.Commands, command => command.StartsWith("--import ", StringComparison.Ordinal) && command.Contains(local, StringComparison.Ordinal));
		Assert.DoesNotContain(wsl.Commands, command => command.StartsWith("/sbin/apk ", StringComparison.Ordinal));
		Assert.Empty(_publisher.Requests);
	}

	/// <summary>
	/// A local source that does not exist fails and names the variable.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingLocalSourceFails()
	{
		_variables["GB_BERTH_WSL_ROOTFS"] = Path.Combine(_folder.FullName, "absent.tar");

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Distribution(new FakeWsl()).EnsureStartedAsync(TestContext.Current.CancellationToken));

		Assert.Contains("GB_BERTH_WSL_ROOTFS", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// An unfinished distribution is removed and made again.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task UnfinishedDistributionIsMadeAgain()
	{
		FakeWsl wsl = new() { Registered = true };

		await Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken);

		Assert.Contains("--unregister berth-test", wsl.Commands);
		Assert.True(wsl.Ready);
	}

	/// <summary>
	/// A distribution that does not run commands is not removed.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task DistributionThatDoesNotStartIsKept()
	{
		FakeWsl wsl = new() { Registered = true, MarkerExitCode = -1 };

		await Assert.ThrowsAsync<InvalidOperationException>(() => Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken));

		Assert.True(wsl.Registered);
		Assert.DoesNotContain("--unregister berth-test", wsl.Commands);
	}

	/// <summary>
	/// A daemon that ends reports the end of its log.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task DaemonThatEndsReportsItsLog()
	{
		FakeWsl wsl = new() { Registered = true, Ready = true, DaemonFails = true };

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Distribution(wsl).EnsureStartedAsync(TestContext.Current.CancellationToken));

		Assert.Contains("failed to start daemon", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// The whole has a time limit, and the caller's own cancellation stays a cancellation.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task TimeLimitAndCancellationDiffer()
	{
		using IDisposable held = await WslFileLock.AcquireAsync(Path.Combine(_folder.FullName, "berth-test.lock"), TestContext.Current.CancellationToken);
		WslDistribution limited = Distribution(new FakeWsl(), TimeSpan.FromMilliseconds(100));
		using CancellationTokenSource cancelled = new(TimeSpan.FromMilliseconds(100));

		await Assert.ThrowsAsync<TimeoutException>(() => limited.EnsureStartedAsync(TestContext.Current.CancellationToken));
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Distribution(new FakeWsl()).EnsureStartedAsync(cancelled.Token));
	}

	private WslDistribution Distribution(FakeWsl wsl, TimeSpan? timeout = null)
	{
		WslDistributionOptions options = new(_folder.FullName, "berth-test", Publisher.Artifact("rootfs.tar.gz", "rootfs"))
		{
			Timeout = timeout ?? TimeSpan.FromSeconds(30),
			PollInterval = TimeSpan.FromMilliseconds(20),
			GetEnvironmentVariable = name => _variables.GetValueOrDefault(name),
		};

		return new WslDistribution(wsl, options, _publisher);
	}

	private sealed class Publisher : HttpMessageHandler
	{
		public string Rootfs { get; set; } = "rootfs";

		public List<string> Requests { get; } = [];

		public static WslArtifact Artifact(string name, string content)
			=> new(new Uri("https://publisher.invalid/" + name), Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content))));

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			string path = request.RequestUri!.AbsolutePath;
			Requests.Add(path);

			return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Rootfs) });
		}
	}
}
