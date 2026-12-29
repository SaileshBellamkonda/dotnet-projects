// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Platform.Linux;

[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The expected value is in lower case.")]
[SuppressMessage("Performance", "CA1861:Avoid constant arrays as arguments", Justification = "Inline expected values keep each test readable.")]
public sealed class BuildKitImageFromDockerfileTest
{
	public BuildKitImageFromDockerfileTest()
	{
		RuntimeSkips.IfNoEngineSocket();
	}

	[Fact]
	public async Task BuildsHeredocDockerfile()
	{
		// Given

		// The legacy builder does not interpret a here-document. It creates an empty
		// file, and the container that runs it fails with an exec format error:
		// https://github.com/testcontainers/testcontainers-dotnet/issues/1247.
		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			RUN cat <<EOF > /entrypoint.sh
			#!/bin/sh
			echo "Hello, BuildKit!"
			EOF
			RUN chmod +x /entrypoint.sh
			ENTRYPOINT ["/entrypoint.sh"]
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.Build();

		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await using IContainer container = CreateKeepAliveContainer(image);

		await container.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		ExecResult readEntrypointResult = await container.ExecAsync(new[] { "cat", "/entrypoint.sh" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		ExecResult runEntrypointResult = await container.ExecAsync(new[] { "/entrypoint.sh" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(0L, readEntrypointResult.ExitCode);
		Assert.StartsWith("#!/bin/sh", readEntrypointResult.Stdout, StringComparison.CurrentCulture);
		Assert.Contains("echo \"Hello, BuildKit!\"", readEntrypointResult.Stdout, StringComparison.CurrentCulture);
		Assert.Equal(0L, runEntrypointResult.ExitCode);
		Assert.Contains("Hello, BuildKit!", runEntrypointResult.Stdout, StringComparison.CurrentCulture);
	}

	[Fact]
	public async Task BuildsFromContextDirectory()
	{
		// Given
		string contextDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;

		await File.WriteAllTextAsync(Path.Combine(contextDirectoryPath, "hello.txt"), "Hello, BuildKit!", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// The Dockerfile directory does not contain the file that the Dockerfile
		// copies. It is only part of the build context directory.
		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			COPY hello.txt /hello.txt
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithContextDirectory(contextDirectoryPath)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.Build();

		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await using IContainer container = CreateKeepAliveContainer(image);

		await container.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		ExecResult execResult = await container.ExecAsync(new[] { "cat", "/hello.txt" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(0L, execResult.ExitCode);
		Assert.Equal("Hello, BuildKit!", execResult.Stdout);
	}

	[Fact]
	public async Task BuildsUpToExpectedTarget()
	{
		// Given
		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName} AS build
			RUN touch /build

			FROM build AS final
			RUN touch /final
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithTarget("build")
			.Build();

		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await using IContainer container = CreateKeepAliveContainer(image);

		await container.StartAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		ExecResult execResult = await container.ExecAsync(new[] { "ls", "/final" }, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.NotEqual(0L, execResult.ExitCode);
	}

	[Fact]
	public async Task BuildsForExpectedPlatform()
	{
		// Given
		IContainerRuntime runtime = RuntimeProvider.Get(null);

		VersionResponse versionResponse = await runtime.System.GetVersionAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Build the image for a platform other than the platform of the Docker host.
		// The Dockerfile does not run an instruction, which keeps the build
		// independent of an emulator such as QEMU. The base image is only used by
		// the platform tests. With the classic image store, pulling it for a foreign
		// platform repoints its tag, which would break a container that runs it.
		string platform = "arm64".Equals(versionResponse.Arch, StringComparison.OrdinalIgnoreCase) ? "linux/amd64" : "linux/arm64";

		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM busybox:1.36.1@sha256:73aaf090f3d85aa34ee199857f03fa3a95c8ede2ffd4cc2cdb5b94e566b11662
			ENV GB_BERTH_PLATFORM="{platform}"
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithPlatform(platform)
			.Build();

		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		ImageInspectResponse imageInspectResponse = await runtime.Images.InspectAsync(image.FullName, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(platform, string.Join("/", imageInspectResponse.Os, imageInspectResponse.Architecture));
	}

	[Fact]
	public async Task AppliesLabelsAndBuildArgumentsToImage()
	{
		// Given
		IContainerRuntime runtime = RuntimeProvider.Get(null);

		string buildArgumentValue = Guid.NewGuid().ToString("D");

		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			ARG MAGIC_NUMBER="0"
			LABEL "gb.berth.magic-number"=$MAGIC_NUMBER
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithBuildArgument("MAGIC_NUMBER", buildArgumentValue)
			.WithLabel("gb.berth.buildkit", bool.TrueString.ToLowerInvariant())
			.Build();

		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		ImageInspectResponse imageInspectResponse = await runtime.Images.InspectAsync(image.FullName, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(buildArgumentValue, imageInspectResponse.Config!.Labels!["gb.berth.magic-number"]);
		Assert.Equal(bool.TrueString.ToLowerInvariant(), imageInspectResponse.Config.Labels["gb.berth.buildkit"]);
		Assert.Contains(ResourceCleanup.CLEANUP_SESSION_LABEL, imageInspectResponse.Config.Labels.Keys);
	}

	[Fact]
	public async Task AppliesImageBuildParametersToBuildCommand()
	{
		// Given
		var fakeLogger = new FakeLogger();

		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			RUN touch /build
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithLogger(fakeLogger)
			.WithCreateParameterModifier(parameters =>
			{
				parameters.NoCache = true;
				parameters.Pull = bool.TrueString;
				parameters.NetworkMode = "none";
				parameters.ShmSize = 67108864;
				parameters.ExtraHosts = ["gb-berth.local:127.0.0.1"];
				parameters.CacheFrom = ["type=local,src=/tmp/gb-berth/cache"];

				// The legacy builder squashes the layers of the built image. BuildKit
				// does not provide an equivalent.
				parameters.Squash = true;
			})
			.Build();

		// When
		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		IReadOnlyList<FakeLogRecord> logRecords = fakeLogger.Collector.GetSnapshot();

		string buildCommand = logRecords.Single(logRecord => logRecord.Message.StartsWith("Build Docker image ", StringComparison.Ordinal)).Message;

		// Then
		Assert.Contains("--no-cache", buildCommand, StringComparison.CurrentCulture);
		Assert.Contains("--pull", buildCommand, StringComparison.CurrentCulture);
		Assert.Contains("--network none", buildCommand, StringComparison.CurrentCulture);
		Assert.Contains("--shm-size 67108864", buildCommand, StringComparison.CurrentCulture);
		Assert.Contains("--add-host gb-berth.local:127.0.0.1", buildCommand, StringComparison.CurrentCulture);
		Assert.Contains("--cache-from type=local,src=/tmp/gb-berth/cache", buildCommand, StringComparison.CurrentCulture);
		Assert.Contains(logRecords, logRecord => logRecord.Level == LogLevel.Warning && logRecord.Message.Contains(nameof(ImageBuildParameters.Squash), StringComparison.Ordinal));
	}

	[Fact]
	public async Task BuildsImageWhenImageBuildParameterCollectionsAreReset()
	{
		// Given
		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			RUN touch /build
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithBuildArgument("MAGIC_NUMBER", "42")
			.WithCreateParameterModifier(parameters =>
			{
				// A parameter modifier can reset a collection of the image build
				// parameters. The Docker CLI command does not enumerate it then.
				parameters.BuildArgs = null;
				parameters.Labels = null!;
			})
			.Build();

		// When
		Exception? exception = await Record.ExceptionAsync(() => image.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Null(exception);
	}

	[Fact]
	public async Task MountsBuildSecret()
	{
		// Given
		const string secretId = "mysecret";

		IContainerRuntime runtime = RuntimeProvider.Get(null);

		string secretValue = Guid.NewGuid().ToString("D");

		// The build secret value does not appear in the Dockerfile. The Dockerfile
		// instructions become the history of the built image, which would report the
		// build secret value that this test asserts is not reported.
		string secretValueHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secretValue)));

		// The first instruction fails the build if the build secret is not readable,
		// the second one fails it if the build secret outlives the instruction that
		// mounts it: https://github.com/testcontainers/testcontainers-dotnet/issues/1406.
		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			RUN --mount=type=secret,id={secretId} [ "$(sha256sum < /run/secrets/{secretId} | cut -d ' ' -f 1)" = "{secretValueHash}" ]
			RUN [ ! -e /run/secrets/{secretId} ]
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithSecret(secretId, secretValue)
			.Build();

		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		(string executable, string[] arguments) = DockerCli.CommandOfRuntime("history", "--no-trunc", image.FullName);
		CliResult imageHistoryResult = await new CliRunner().CaptureAsync(new CliCommand(executable, arguments), TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		ImageInspectResponse imageInspectResponse = await runtime.Images.InspectAsync(image.FullName, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		string imageHistoryResponse = imageHistoryResult.EnsureSuccess(CliResource.Image).OutputText;

		// The image history reports the instruction that mounts the build secret. Its
		// hash confirms that the assertion below inspects the instructions, and does
		// not pass because the image history is empty.
		Assert.Contains(secretValueHash, imageHistoryResponse, StringComparison.CurrentCulture);
		Assert.DoesNotContain(secretValue, imageHistoryResponse, StringComparison.CurrentCulture);
		Assert.DoesNotContain(secretValue, JsonSerializer.Serialize(imageInspectResponse), StringComparison.CurrentCulture);
	}

	[Fact]
	public async Task MountsBuildSecretFromFile()
	{
		// Given
		const string secretId = "mysecret";

		string secretValue = Guid.NewGuid().ToString("D");

		string secretFilePath = Path.Combine(Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName, secretId);

		await File.WriteAllTextAsync(secretFilePath, secretValue, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			RUN --mount=type=secret,id={secretId} [ "$(cat /run/secrets/{secretId})" = "{secretValue}" ]
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithSecret(secretId, FilePath.Of(secretFilePath))
			.Build();

		// When
		Exception? exception = await Record.ExceptionAsync(() => image.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Null(exception);
	}

	[Fact]
	public async Task RemovesDockerCliContainerWhenCleanUpIsDisabled()
	{
		// Given
		const string secretId = "mysecret";

		// The Docker CLI container is an implementation detail of the image build.
		// Disabling the cleanup keeps the built image, it does not keep the container
		// that built it, which carries the build secrets.
		IContainerRuntime runtime = RuntimeProvider.Get(null);

		string labelValue = Guid.NewGuid().ToString("D");

		// Derive a Docker CLI image for this test only. The ancestor filter resolves
		// the image id, so an image of its own makes the Docker CLI container of this
		// test the only container that the filter matches, independent of the image
		// builds that run at the same time.
		await using IFutureDockerImage cliImage = new ImageFromDockerfileBuilder()
			.WithDockerfileDirectory(CreateDockerfileDirectory($"""
				FROM {CommonImages.DockerCli.FullName}
				LABEL "gb.berth.docker-cli"="{labelValue}"
				"""))
			.Build();

		await cliImage.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			RUN --mount=type=secret,id={secretId} [ -s /run/secrets/{secretId} ]
			""");

		IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(cliImage)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithSecret(secretId, Guid.NewGuid().ToString("D"))
			.WithCleanUp(false)
			.Build();

		string imageName = string.Empty;

		try
		{
			await image.CreateAsync(TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			imageName = image.FullName;

			// When
			await image.DisposeAsync()
				.ConfigureAwait(true);

			FilterByProperty containerFilters = new FilterByProperty().Add("ancestor", cliImage.FullName);

			IReadOnlyList<ContainerListResponse> containers = await runtime.Containers.ListAsync(containerFilters, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			// Then
			Assert.Empty(containers);
		}
		finally
		{
			// Disabling the cleanup takes the built image out of the cleanup
			// session, which makes this test responsible for it.
			if (!string.IsNullOrEmpty(imageName))
			{
				await runtime.Images.DeleteAsync(imageName, TestContext.Current.CancellationToken)
					.ConfigureAwait(true);
			}
		}
	}

	[Fact]
	public async Task LogsRedactedBuildCommandAndBuildOutputAtDebugLevel()
	{
		// Given
		var fakeLogger = new FakeLogger();

		string buildArgumentValue = Guid.NewGuid().ToString("D");

		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			ARG TOKEN
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.WithBuildArgument("TOKEN", buildArgumentValue)
			.WithLogger(fakeLogger)
			.Build();

		// When
		await image.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		IReadOnlyList<FakeLogRecord> logRecords = fakeLogger.Collector.GetSnapshot();

		// Then
		Assert.Contains(logRecords, logRecord => logRecord.Level == LogLevel.Debug && logRecord.Message.Contains("--build-arg TOKEN=***", StringComparison.Ordinal));
		Assert.Contains(logRecords, logRecord => logRecord.Level == LogLevel.Debug && logRecord.Message.Contains("build output:", StringComparison.Ordinal));
		Assert.DoesNotContain(logRecords, logRecord => logRecord.Message.Contains(buildArgumentValue, StringComparison.Ordinal));
		Assert.DoesNotContain(logRecords, logRecord => logRecord.Level > LogLevel.Debug && logRecord.Message.Contains("buildx build", StringComparison.Ordinal));
		Assert.DoesNotContain(logRecords, logRecord => logRecord.Level > LogLevel.Debug && logRecord.Message.Contains("build output:", StringComparison.Ordinal));
	}

	[Fact]
	public async Task ThrowsWhenBuildFails()
	{
		// Given
		string dockerfileDirectoryPath = CreateDockerfileDirectory($"""
			FROM {CommonImages.Alpine.FullName}
			RUN command-that-does-not-exist
			""");

		await using IFutureDockerImage image = new BuildKitImageFromDockerfileBuilder(CommonImages.DockerCli)
			.WithDockerfileDirectory(dockerfileDirectoryPath)
			.Build();

		// When
		ImageBuildFailedException exception = await Assert.ThrowsAsync<ImageBuildFailedException>(() => image.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.StartsWith("Docker image ", exception.Message, StringComparison.CurrentCulture);
		Assert.Contains(" has not been created.", exception.Message, StringComparison.CurrentCulture);
		Assert.Contains("command-that-does-not-exist", exception.Message, StringComparison.CurrentCulture);
	}

	private static string CreateDockerfileDirectory(string dockerfile)
	{
		string dockerfileDirectoryPath = Directory.CreateDirectory(Path.Combine(TestSession.TempDirectoryPath, Guid.NewGuid().ToString("D"))).FullName;
		// Raw string literals keep the CRLF line ends of this file, which a here-document does not accept.
		File.WriteAllText(Path.Combine(dockerfileDirectoryPath, "Dockerfile"), dockerfile.Replace("\r\n", "\n", StringComparison.Ordinal));
		return dockerfileDirectoryPath;
	}

	private static IContainer CreateKeepAliveContainer(IImage image) =>
		// The images that the tests build either exit immediately or do not have an
		// entrypoint at all. Keep the container running, so that the tests can inspect
		// the image content.
		new ContainerBuilder(image)
			.WithEntrypoint("/bin/sh", "-c")
			.WithCommand("trap 'exit 0' TERM; sleep infinity & wait $!")
			.Build();
}
