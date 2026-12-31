namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Drives a real engine through the driver. Each test removes what it creates, also when it fails.
/// </summary>
[Trait("Category", "Docker")]
public sealed class DockerRuntimeIntegrationTest : IAsyncLifetime
{
	private const string IMAGE = "alpine:3.20.0@sha256:77726ef6b57ddf65bb551896826ec38bc3e53f75cdde31354fbffb4f25238ebd";

	private const string WEB_IMAGE = "nginx:1.26.3-alpine3.20@sha256:1eadbb07820339e8bbfed18c771691970baee292ec4ab2558f1453d26153e22d";

	private readonly DockerRuntime _runtime = new(new CliRunner());

	private readonly string _label = "berth.test=" + Guid.NewGuid().ToString("N");

	private IRuntimeContainerOperations Containers => _runtime.Containers;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc />
	public async ValueTask InitializeAsync() => await _runtime.Images.PullAsync(new() { FromImage = IMAGE }, null, null, Token)
			.ConfigureAwait(false);

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		IReadOnlyList<ContainerListResponse> containers = await Containers.ListAsync(new FilterByProperty().Add("label", _label), CancellationToken.None)
			.ConfigureAwait(false);

		foreach (ContainerListResponse container in containers)
		{
			await Containers.RemoveAsync(container.ID!, CancellationToken.None)
				.ConfigureAwait(false);
		}
	}

	/// <summary>
	/// A container is created with its settings, started, inspected, paused, stopped and removed.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ContainerGoesThroughItsLife()
	{
		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = Parameters("sh", "-c", "touch /ready; exec sleep 600");
		parameters.Env = ["SINGLE=a b", "MULTI=line1\nline2"];
		parameters.WorkingDir = "/tmp";
		parameters.Healthcheck = new() { Test = ["CMD-SHELL", "test -f /ready"], Interval = TimeSpan.FromSeconds(1) };

		string id = await Containers.CreateAsync(parameters, Token);
		await Containers.StartAsync(id, Token);

		ContainerInspectResponse container = await Containers.InspectAsync(id, Token);
		while (container.State!.Health!.Status == "starting")
		{
			await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
			container = await Containers.InspectAsync(id, Token);
		}

		Assert.Equal("healthy", container.State.Health.Status);

		ExecResult env = await Containers.ExecAsync(id, ["sh", "-c", "printf '%s|%s|' \"$SINGLE\" \"$MULTI\"; pwd; echo oops >&2; exit 3"], Token);
		Assert.Equal("a b|line1\nline2|/tmp\n", env.Stdout);
		Assert.Equal("oops\n", env.Stderr);
		Assert.Equal(3, env.ExitCode);

		await Containers.PauseAsync(id, Token);
		Assert.Equal("paused", (await Containers.InspectAsync(id, Token)).State!.Status);
		GoldBull.ContainerRuntimes.Models.DockerApiException paused = await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(() => Containers.ExecAsync(id, ["true"], Token));
		Assert.Equal(HttpStatusCode.Conflict, paused.StatusCode);
		await Containers.UnpauseAsync(id, Token);

		await Containers.StopAsync(id, Token);
		Assert.Equal("exited", (await Containers.InspectAsync(id, Token)).State!.Status);
		Assert.Contains(await Containers.ListAsync(new FilterByProperty().Add("label", _label), Token), entry => entry.ID == id);

		await Containers.RemoveAsync(id, Token);
		await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerContainerNotFoundException>(() => Containers.InspectAsync(id, Token));
	}

	/// <summary>
	/// A port published on a random host port is reached under the host the runtime names.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PublishedPortIsReachable()
	{
		await _runtime.Images.PullAsync(new() { FromImage = WEB_IMAGE }, null, null, Token);
		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = Parameters();
		parameters.Image = WEB_IMAGE;
		parameters.HostConfig.PortBindings = new Dictionary<string, IList<GoldBull.ContainerRuntimes.Models.PortBinding>> { ["80/tcp"] = [new()] };

		string id = await Containers.CreateAsync(parameters, Token);
		await Containers.StartAsync(id, Token);
		ContainerInspectResponse container = await Containers.InspectAsync(id, Token);

		string port = container.NetworkSettings!.Ports!["80/tcp"][0].HostPort!;
		// The configured override comes first, as it does for the library's containers.
		string host = BerthSettings.DockerHostOverride ?? _runtime.GetPublishedPortHost(container);
		Uri address = new($"http://{host}:{port}/");

		Assert.Contains("nginx", await GetWhenReadyAsync(address), StringComparison.Ordinal);
	}

	/// <summary>
	/// Archives go into a container that has not started and come back byte for byte, with their owner and mode.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ArchivesAreCopiedBothWays()
	{
		byte[] data = [.. Enumerable.Range(0, 100_000).Select(index => (byte)index)];
		string id = await Containers.CreateAsync(Parameters("sleep", "600"), Token);

		await Containers.CopyToAsync(id, "/tmp", Archive("data.bin", data), Token);
		await Containers.StartAsync(id, Token);

		ExecResult stat = await Containers.ExecAsync(id, ["stat", "-c", "%u:%g %a %s", "/tmp/data.bin"], Token);
		Assert.Equal("1000:1001 640 100000\n", stat.Stdout);

		Stream archive = await Containers.CopyFromAsync(id, "/tmp/data.bin", Token);
		await using (archive.ConfigureAwait(true))
		{
			TarInputStream tar = new(archive, Encoding.UTF8);
			await using (tar.ConfigureAwait(true))
			{
				TarEntry entry = tar.GetNextEntry();
				MemoryStream content = new();
				await using (content.ConfigureAwait(true))
				{
					tar.CopyEntryContents(content);

					Assert.Equal("data.bin", entry.Name);
					Assert.Equal(data, content.ToArray());
				}
			}
		}

		await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(() => Containers.CopyToAsync(id, "/no/such/dir", Archive("x", data), Token));
		await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(() => Containers.CopyFromAsync(id, "/no/such/file", Token));
		await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerContainerNotFoundException>(() => Containers.CopyToAsync("berth-missing", "/tmp", Archive("x", data), Token));
	}

	/// <summary>
	/// Followed logs reach the consumer while the container runs, and the two streams stay apart.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FollowedLogsReachTheConsumer()
	{
		string id = await Containers.CreateAsync(Parameters("sh", "-c", "echo out; echo err >&2; sleep 2; echo last; exit 4"), Token);
		await Containers.StartAsync(id, Token);

		using IOutputConsumer consumer = Consume.RedirectStdoutAndStderrToStream(new MemoryStream(), new MemoryStream());
		await Containers.ReadLogsAsync(id, new() { Follow = true }, consumer.Stdout, consumer.Stderr, Token);

		Assert.Equal("out\nlast\n", Text(consumer.Stdout));
		Assert.Equal("err\n", Text(consumer.Stderr));
		Assert.Equal(4, await Containers.WaitAsync(id, Token));
	}

	/// <summary>
	/// The start attaches the output, so a container that removes itself at once loses nothing.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ShortAutoRemovedRunKeepsItsOutput()
	{
		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = Parameters("sh", "-c", "echo out; echo err >&2; exit 3");
		parameters.HostConfig = new() { AutoRemove = true };
		string id = await Containers.CreateAsync(parameters, Token);

		using IOutputConsumer consumer = Consume.RedirectStdoutAndStderrToStream(new MemoryStream(), new MemoryStream());
		Task copy = await Containers.StartAttachedAsync(id, consumer.Stdout, consumer.Stderr, Token, Token);
		await copy.ConfigureAwait(true);

		Assert.Equal("out\n", Text(consumer.Stdout));
		Assert.Equal("err\n", Text(consumer.Stderr));
	}

	/// <summary>
	/// A container that cannot start throws, also when the engine removes it.
	/// </summary>
	/// <param name="autoRemove">Whether the engine removes the container.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AttachedStartOfAMissingExecutableThrows(bool autoRemove)
	{
		GoldBull.ContainerRuntimes.Models.CreateContainerParameters parameters = Parameters("no-such-command");
		parameters.HostConfig = new() { AutoRemove = autoRemove };
		string id = await Containers.CreateAsync(parameters, Token);

		await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(
			() => Containers.StartAttachedAsync(id, Stream.Null, Stream.Null, Token, Token));
	}

	/// <summary>
	/// Following stops when the caller cancels.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FollowingCanBeCancelled()
	{
		string id = await Containers.CreateAsync(Parameters("sleep", "600"), Token);
		await Containers.StartAsync(id, Token);
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Token);

		cancellation.CancelAfter(TimeSpan.FromSeconds(2));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => Containers.ReadLogsAsync(id, new() { Follow = true }, Stream.Null, Stream.Null, cancellation.Token));
	}

	// The port is open before the server answers, so a refused or dropped request is tried again.
	private static async Task<string> GetWhenReadyAsync(Uri address)
	{
		using HttpClient client = new() { Timeout = TimeSpan.FromSeconds(5) };

		for (int attempt = 1; ; attempt++)
		{
			try
			{
				return await client.GetStringAsync(address, Token)
					.ConfigureAwait(false);
			}
			catch (Exception e) when (attempt < 10 && e is HttpRequestException or TaskCanceledException && !Token.IsCancellationRequested)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(500), Token)
					.ConfigureAwait(false);
			}
		}
	}

	private GoldBull.ContainerRuntimes.Models.CreateContainerParameters Parameters(params string[] command)
	{
		string[] label = _label.Split('=');

		return new() { Image = IMAGE, Cmd = command, Labels = new Dictionary<string, string> { [label[0]] = label[1] } };
	}

	private static MemoryStream Archive(string name, byte[] data)
	{
		MemoryStream archive = new();

		using (TarOutputStream tar = new(archive, Encoding.UTF8) { IsStreamOwner = false })
		{
			TarEntry entry = TarEntry.CreateTarEntry(name);
			entry.Size = data.Length;
			entry.TarHeader.Mode = Convert.ToInt32("640", 8);
			entry.UserId = 1000;
			entry.GroupId = 1001;
			tar.PutNextEntry(entry);
			tar.Write(data);
			tar.CloseEntry();
		}

		archive.Position = 0;
		return archive;
	}

	private static string Text(Stream stream) => Encoding.UTF8.GetString(((MemoryStream)stream).ToArray());
}
