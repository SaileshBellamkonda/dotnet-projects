namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// Covers the image commands against what the engine printed, without an engine.
/// </summary>
public sealed class DockerImageCommandsTest
{
	private const string ENGINE = "unix:///var/run/docker.sock";

	/// <summary>
	/// A pull uses a configuration folder of its own, on the engine of the current context, and removes the folder.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PullUsesItsOwnConfiguration()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("{\"Endpoints\":{\"docker\":{\"Host\":\"" + ENGINE + "\",\"SkipTLSVerify\":false}},\"TLSMaterial\":{}}"), FakeCliRunner.Success("one\ntwo"));
		List<string?> progress = [];
		Mock<IProgress<GoldBull.ContainerRuntimes.Models.JSONMessage>> receiver = new();
		receiver.Setup(item => item.Report(It.IsAny<GoldBull.ContainerRuntimes.Models.JSONMessage>())).Callback<GoldBull.ContainerRuntimes.Models.JSONMessage>(message => progress.Add(message.Status));

		await Runtime(runner).Images.PullAsync(new() { FromImage = "alpine:3", Platform = "linux/amd64" }, null, receiver.Object, TestContext.Current.CancellationToken);

		Assert.Equal(["context", "inspect", "--format", "{{json .}}"], runner.Commands[0].Arguments);
		CliCommand pull = runner.Commands[1];
		Assert.Equal(["--config", pull.Arguments[1], "pull", "--platform", "linux/amd64", "alpine:3"], pull.Arguments);
		Assert.Equal(ENGINE, pull.Environment!["DOCKER_HOST"]);
		Assert.False(pull.Environment.ContainsKey("DOCKER_CERT_PATH"));
		Assert.False(pull.Environment.ContainsKey("DOCKER_TLS_VERIFY"));
		Assert.Equal("{\"auths\":{\"berth.invalid\":{}}}", Assert.Single(runner.Configurations));
		Assert.False(Directory.Exists(pull.Arguments[1]));
		Assert.Equal(["one", "two"], progress);
	}

	/// <summary>
	/// A password reaches the command through standard input only.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PasswordGoesThroughStandardInput()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success("Login Succeeded"), FakeCliRunner.Success(string.Empty));
		GoldBull.ContainerRuntimes.Models.AuthConfig credentials = new() { ServerAddress = "registry:5000", Username = "user", Password = "pass word" };

		await new DockerRuntime(runner, _ => "tcp://engine:2375").Images.PullAsync(new() { FromImage = "registry:5000/a:1" }, credentials, null, TestContext.Current.CancellationToken);

		CliCommand login = runner.Commands[0];
		Assert.Equal(["--config", login.Arguments[1], "login", "--username", "user", "--password-stdin", "registry:5000"], login.Arguments);
		Assert.Equal("tcp://engine:2375", login.Environment!["DOCKER_HOST"]);
		Assert.Equal("pass word", Assert.Single(runner.Inputs));
		Assert.Equal(login.Arguments[1], runner.Commands[1].Arguments[1]);
		Assert.DoesNotContain(runner.Commands.SelectMany(command => command.Arguments), argument => argument.Contains("pass word", StringComparison.Ordinal));
	}

	/// <summary>
	/// An identity token is written into the configuration folder, because the login command does not take one.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task IdentityTokenGoesIntoTheConfiguration()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty));
		GoldBull.ContainerRuntimes.Models.AuthConfig credentials = new() { ServerAddress = "registry", IdentityToken = "token" };

		await new DockerRuntime(runner, _ => ENGINE).Images.PullAsync(new() { FromImage = "registry/a:1" }, credentials, null, TestContext.Current.CancellationToken);

		Assert.Single(runner.Commands);
		Assert.Contains("\"registry\":{\"identitytoken\":\"token\"}", Assert.Single(runner.Configurations), StringComparison.Ordinal);
	}

	/// <summary>
	/// A build reads its context from standard input and its secrets from files that do not outlive it.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task BuildArgumentsCoverTheParameters()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty));
		Func<CancellationToken, Task<byte[]>> secret = _ => Task.FromResult<byte[]>("hidden"u8.ToArray());
		MemoryStream context = new("tar"u8.ToArray());
		await using (context.ConfigureAwait(true))
		{
			ImageBuildRequest request = new(
				new()
				{
					Dockerfile = "docker/Dockerfile",
					Target = "final",
					Platform = "linux/amd64",
					NetworkMode = "host",
					ShmSize = 1024,
					NoCache = true,
					Pull = "true",
					SuppressOutput = true,
					ExtraHosts = ["a:1.2.3.4"],
					CacheFrom = ["cache"],
					Tags = ["one:1", "two:2"],
					BuildArgs = new Dictionary<string, string> { ["ARG"] = "v" },
					Labels = new Dictionary<string, string> { ["l"] = "1" },
					Version = "2",
					Remove = true,
				},
				context)
			{
				Secrets = new Dictionary<string, Func<CancellationToken, Task<byte[]>>> { ["key"] = secret },
				Ssh = new Dictionary<string, IEnumerable<string>> { ["default"] = [], ["other"] = ["/a", "/b"] },
			};

			await Runtime(runner).Images.BuildAsync(request, null, TestContext.Current.CancellationToken);

			CliCommand build = Assert.Single(runner.Commands);
			string source = build.Arguments[build.Arguments.ToList().IndexOf("--secret") + 1];
			Assert.Equal(
				[
					"build", "--progress", "plain", "--load", "--file", "docker/Dockerfile", "--target", "final", "--platform", "linux/amd64",
					"--network", "host", "--shm-size", "1024", "--no-cache", "--pull", "--quiet", "--add-host", "a:1.2.3.4", "--cache-from", "cache",
					"--tag", "one:1", "--tag", "two:2", "--build-arg", "ARG", "--label", "l=1", "--secret", source,
					"--ssh", "default", "--ssh", "other=/a,/b", "-",
				],
				build.Arguments);
			Assert.StartsWith("id=key,src=", source, StringComparison.Ordinal);
			Assert.Equal("hidden", Assert.Single(runner.Secrets));
			Assert.False(File.Exists(source["id=key,src=".Length..]));
			Assert.Same(context, build.StandardInput);
			Assert.Equal("v", build.Environment!["ARG"]);
		}
	}

	/// <summary>
	/// A parameter the command cannot express throws and starts nothing.
	/// </summary>
	/// <param name="parameter">The parameter.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("AuthConfigs")]
	[InlineData("CPUPeriod")]
	[InlineData("CPUQuota")]
	[InlineData("CPUSetCPUs")]
	[InlineData("CPUShares")]
	[InlineData("ForceRemove")]
	[InlineData("Memory")]
	[InlineData("MemorySwap")]
	[InlineData("Outputs")]
	[InlineData("RemoteContext")]
	[InlineData("Remove")]
	[InlineData("Squash")]
	[InlineData("Version")]
	public async Task InexpressibleBuildParameterThrows(string parameter)
	{
		GoldBull.ContainerRuntimes.Models.ImageBuildParameters parameters = new();
		PropertyInfo property = typeof(GoldBull.ContainerRuntimes.Models.ImageBuildParameters).GetProperty(parameter)!;
		Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;

		property.SetValue(parameters, type == typeof(string) ? "1" : type == typeof(long) ? 1L : type == typeof(bool) ? parameter == "Squash" : new Dictionary<string, GoldBull.ContainerRuntimes.Models.AuthConfig> { ["r"] = new() });

		FakeCliRunner runner = new();

		RuntimeSettingNotSupportedException exception = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(
			() => Runtime(runner).Images.BuildAsync(new(parameters, Stream.Null), null, TestContext.Current.CancellationToken));

		Assert.Equal("ImageBuildParameters." + parameter, exception.Setting.Name);
		Assert.Empty(runner.Commands);
	}

	/// <summary>
	/// The output of a build arrives line by line, and a failed build throws.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FailedBuildThrowsAfterItsOutput()
	{
		CliResult failure = new(1, default, Encoding.UTF8.GetBytes(Recorded.Text("build-failure.stderr.txt")));
		List<string?> progress = [];
		Mock<IProgress<GoldBull.ContainerRuntimes.Models.JSONMessage>> receiver = new();
		receiver.Setup(item => item.Report(It.IsAny<GoldBull.ContainerRuntimes.Models.JSONMessage>())).Callback<GoldBull.ContainerRuntimes.Models.JSONMessage>(message => progress.Add(message.Stream));

		GoldBull.ContainerRuntimes.Models.DockerApiException exception = await Assert.ThrowsAsync<GoldBull.ContainerRuntimes.Models.DockerApiException>(
			() => Runtime(new(failure)).Images.BuildAsync(new(new(), Stream.Null), receiver.Object, TestContext.Current.CancellationToken));

		Assert.Contains("exit code: 7", exception.ResponseBody, StringComparison.Ordinal);
		Assert.Contains(progress, line => line!.Contains(">>> RUN exit 7", StringComparison.Ordinal));
	}

	/// <summary>
	/// The inspection of an image maps to the model, and the list inspects each ID once.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ImagesAreRead()
	{
		string json = Recorded.Text("image-inspect.json");
		FakeCliRunner runner = new(FakeCliRunner.Success(json), FakeCliRunner.Success("id\nid\n"), FakeCliRunner.Success(json), FakeCliRunner.Success(string.Empty));
		IRuntimeImageOperations images = Runtime(runner).Images;

		ImageInspectResponse image = await images.InspectAsync("alpine:3.20.0", TestContext.Current.CancellationToken);
		IReadOnlyList<ImagesListResponse> listed = await images.ListAsync(new FilterByProperty().Add("reference", "alpine:3.20.0"), TestContext.Current.CancellationToken);
		await images.DeleteAsync("alpine:3.20.0", TestContext.Current.CancellationToken);

		Assert.StartsWith("sha256:", image.ID, StringComparison.Ordinal);
		Assert.Contains("alpine:3.20.0", image.RepoTags!);
		Assert.Equal("linux", image.Os);
		Assert.Equal("amd64", image.Architecture);
		Assert.Equal(2024, image.Created!.Value.Year);
		Assert.Empty(image.Config!.Labels!);
		Assert.Equal(image.ID, Assert.Single(listed).ID);
		Assert.Equal(["image", "ls", "--no-trunc", "--quiet", "--filter", "reference=alpine:3.20.0"], runner.Commands[1].Arguments);
		Assert.Equal(["image", "inspect", "--format", "{{json .}}", "id"], runner.Commands[2].Arguments);
		Assert.Equal(["image", "rm", "--force", "alpine:3.20.0"], runner.Commands[3].Arguments);
	}

	/// <summary>
	/// The messages about images and registries give the exception and its status.
	/// </summary>
	/// <param name="recording">The recorded error.</param>
	/// <param name="status">The expected status.</param>
	[Theory]
	[InlineData("missing-image-inspect.stderr.txt", HttpStatusCode.NotFound)]
	[InlineData("pull-missing-tag.stderr.txt", HttpStatusCode.NotFound)]
	[InlineData("pull-missing-repository.stderr.txt", HttpStatusCode.NotFound)]
	[InlineData("pull-missing-in-registry.stderr.txt", HttpStatusCode.NotFound)]
	[InlineData("pull-unauthorized.stderr.txt", HttpStatusCode.Unauthorized)]
	[InlineData("login-wrong-password.stderr.txt", HttpStatusCode.Unauthorized)]
	public void RecordedFailureIsClassified(string recording, HttpStatusCode status)
	{
		GoldBull.ContainerRuntimes.Models.DockerApiException exception = CliError.ToException(CliResource.Image, FakeCliRunner.Failure(Recorded.Text(recording)));

		Assert.Equal(status, exception.StatusCode);
		Assert.Equal(status == HttpStatusCode.NotFound, exception is GoldBull.ContainerRuntimes.Models.DockerImageNotFoundException);
	}

	private static DockerRuntime Runtime(FakeCliRunner runner) => new(runner, _ => null);

	/// <summary>
	/// The value of a build argument reaches the command through its environment, not through its arguments.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task BuildArgumentValuesStayOffTheCommandLine()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty));
		MemoryStream context = new();
		await using (context.ConfigureAwait(true))
		{
			ImageBuildRequest request = new(new() { BuildArgs = new Dictionary<string, string> { ["TOKEN"] = "hidden", ["BUILDKIT_INLINE_CACHE"] = "1" } }, context);

			await Runtime(runner).Images.BuildAsync(request, null, TestContext.Current.CancellationToken);

			CliCommand build = Assert.Single(runner.Commands);
			Assert.DoesNotContain(build.Arguments, argument => argument.Contains("hidden", StringComparison.Ordinal));
			Assert.Equal("hidden", build.Environment!["TOKEN"]);

			// A setting of the builder is not a secret, and as a variable it would configure the command.
			Assert.Contains("BUILDKIT_INLINE_CACHE=1", build.Arguments);
			Assert.False(build.Environment.ContainsKey("BUILDKIT_INLINE_CACHE"));
		}
	}

	/// <summary>
	/// A build argument whose variable would configure the command itself throws and starts nothing.
	/// </summary>
	/// <param name="name">The name of the build argument.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[InlineData("PATH")]
	[InlineData("DOCKER_HOST")]
	[InlineData("BUILDX_BUILDER")]
	[InlineData("LD_PRELOAD")]
	[InlineData("A=B")]
	[InlineData("")]
	public async Task BuildArgumentThatWouldConfigureTheCommandThrows(string name)
	{
		FakeCliRunner runner = new();
		MemoryStream context = new();
		await using (context.ConfigureAwait(true))
		{
			ImageBuildRequest request = new(new() { BuildArgs = new Dictionary<string, string> { [name] = "hidden" } }, context);

			RuntimeSettingNotSupportedException exception = await Assert.ThrowsAsync<RuntimeSettingNotSupportedException>(() => Runtime(runner).Images.BuildAsync(request, null, TestContext.Current.CancellationToken));

			Assert.DoesNotContain("hidden", exception.Message, StringComparison.Ordinal);
			Assert.Empty(runner.Commands);
		}
	}

	/// <summary>
	/// The configuration and secret files are readable by their owner only.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FilesWithSecretsArePrivate()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no Unix file modes.");

		FakeCliRunner runner = new(FakeCliRunner.Success(string.Empty), FakeCliRunner.Success(string.Empty));
		Func<CancellationToken, Task<byte[]>> secret = _ => Task.FromResult<byte[]>("hidden"u8.ToArray());
		MemoryStream context = new();
		await using (context.ConfigureAwait(true))
		{
			await new DockerRuntime(runner, _ => ENGINE).Images.PullAsync(new() { FromImage = "alpine:3" }, null, null, TestContext.Current.CancellationToken);
			await Runtime(runner).Images.BuildAsync(new(new(), context) { Secrets = new Dictionary<string, Func<CancellationToken, Task<byte[]>>> { ["key"] = secret } }, null, TestContext.Current.CancellationToken);

			const UnixFileMode file = UnixFileMode.UserRead | UnixFileMode.UserWrite;
			const UnixFileMode folder = file | UnixFileMode.UserExecute;
			Assert.Equal([file, folder, file, folder], runner.Modes);
		}
	}

	/// <summary>
	/// The configuration folder of a pull has no contexts, so the TLS files of the current one are passed on.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PullCarriesTheTlsFilesOfTheContext()
	{
		FakeCliRunner runner = new(FakeCliRunner.Success(Recorded.Text("context-inspect-tls.json")), FakeCliRunner.Success(string.Empty));

		await Runtime(runner).Images.PullAsync(new() { FromImage = "alpine:3" }, null, null, TestContext.Current.CancellationToken);

		IReadOnlyDictionary<string, string> environment = runner.Commands[1].Environment!;
		Assert.Equal("tcp://engine:2376", environment["DOCKER_HOST"]);
		Assert.Equal(Path.Combine("/contexts/tls/71614c1f", "docker"), environment["DOCKER_CERT_PATH"]);
		Assert.Equal("1", environment["DOCKER_TLS_VERIFY"]);
	}
}
