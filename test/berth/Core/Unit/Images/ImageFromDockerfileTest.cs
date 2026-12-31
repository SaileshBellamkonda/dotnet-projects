// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

using System.Collections.ObjectModel;

namespace GoldBull.Berth.Unit.Images;

[SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "The tests hold the type that the code under test declares.")]
public sealed class ImageFromDockerfileTest : IDisposable
{
	private readonly IList<string> _dockerfileArchiveFilePaths = [];

	public void Dispose()
	{
		foreach (string dockerfileArchiveFilePath in _dockerfileArchiveFilePaths)
		{
			File.Delete(dockerfileArchiveFilePath);
		}
	}

	[Fact]
	public void DockerfileArchiveGetBaseImages()
	{
		// Given
		DockerImage[] expected =
		[
			new DockerImage("mcr.microsoft.com/dotnet/sdk:8.0"),
			new DockerImage("mcr.microsoft.com/dotnet/runtime:8.0"),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-jammy"),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-noble"),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-alpine"),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/amd64")),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/arm64")),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/arm/v6")),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/arm/v7")),
			new DockerImage("mcr.microsoft.com/dotnet/sdk:8.0-alpine"),
			new DockerImage("mcr.microsoft.com/dotnet/runtime:8.0-alpine"),
			new DockerImage("mcr.microsoft.com/dotnet/sdk:8.0.414"),
		];

		IImage image = new DockerImage("localhost/gb-berth", Guid.NewGuid().ToString("D"), string.Empty);

		// The Dockerfile does not contain a default value.
		Dictionary<string, string> buildArguments = new()
		{
			{ "SDK_VERSION_8_0", "8.0.414" }
		};

		DockerfileArchive dockerfileArchive = new(null, "Assets/pullBaseImages/", "Dockerfile", image, buildArguments, NullLogger.Instance);

		// When
		IEnumerable<IImage> actual = dockerfileArchive.GetBaseImages();

		// Then
		Assert.Equivalent(expected, actual);
	}

	[Fact]
	public void DockerfileArchiveGetBaseImagesForTargetPlatform()
	{
		// Given
		ContainerRuntimes.Models.Platform targetPlatform = new("linux/s390x");

		DockerImage[] expected =
		[
			new DockerImage("mcr.microsoft.com/dotnet/sdk:8.0", targetPlatform),
			new DockerImage("mcr.microsoft.com/dotnet/runtime:8.0", targetPlatform),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-jammy", targetPlatform),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-noble", targetPlatform),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-alpine", targetPlatform),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/amd64")),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/arm64")),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/arm/v6")),
			new DockerImage("mcr.microsoft.com/dotnet/aspnet:8.0-azurelinux3.0", new ContainerRuntimes.Models.Platform("linux/arm/v7")),
			new DockerImage("mcr.microsoft.com/dotnet/sdk:8.0-alpine"),
			new DockerImage("mcr.microsoft.com/dotnet/runtime:8.0-alpine", targetPlatform),
			new DockerImage("mcr.microsoft.com/dotnet/sdk:8.0.414", targetPlatform),
		];

		IImage image = new DockerImage("localhost/gb-berth", Guid.NewGuid().ToString("D"), string.Empty);

		// The Dockerfile does not contain a default value.
		Dictionary<string, string> buildArguments = new()
		{
			{ "SDK_VERSION_8_0", "8.0.414" }
		};

		DockerfileArchive dockerfileArchive = new(null, "Assets/pullBaseImages/", "Dockerfile", image, buildArguments, NullLogger.Instance);

		// When
		IEnumerable<IImage> actual = dockerfileArchive.GetBaseImages(targetPlatform.Value);

		// Then
		Assert.Equivalent(expected, actual);
	}

	[Fact]
	public async Task DockerfileArchiveTar()
	{
		// Given
		IImage image = new DockerImage("localhost/gb-berth", Guid.NewGuid().ToString("D"), string.Empty);

		SortedSet<string> expected =
		[ ".dockerignore", "Dockerfile", "setup/setup.sh" ];

		SortedSet<string> actual = [];

		ReadOnlyDictionary<string, string> buildArguments = new(new Dictionary<string, string>());

		DockerfileArchive dockerfileArchive = new(null, "Assets/", "Dockerfile", image, buildArguments, NullLogger.Instance);

		string dockerfileArchiveFilePath = await dockerfileArchive.Tar(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_dockerfileArchiveFilePaths.Add(dockerfileArchiveFilePath);

		// When
		FileStream tarOut = new(dockerfileArchiveFilePath, FileMode.Open, FileAccess.Read);
		await using (tarOut.ConfigureAwait(true))
		{
			using TarArchive tarIn = TarArchive.CreateInputTarArchive(tarOut, Encoding.Default);
			tarIn.ProgressMessageEvent += (_, entry, _) => actual.Add(entry.Name);
			tarIn.ListContents();
		}

		// Then
		Assert.Equal(expected, actual);
	}

	[Fact]
	public async Task DockerfileArchiveTarCreatesUniqueFile()
	{
		// Given
		IImage image = new DockerImage("localhost/gb-berth", Guid.NewGuid().ToString("D"), string.Empty);

		ReadOnlyDictionary<string, string> buildArguments = new(new Dictionary<string, string>());

		DockerfileArchive dockerfileArchive = new(null, "Assets/", "Dockerfile", image, buildArguments, NullLogger.Instance);

		// When
		string dockerfileArchiveFilePath1 = await dockerfileArchive.Tar(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		string dockerfileArchiveFilePath2 = await dockerfileArchive.Tar(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_dockerfileArchiveFilePaths.Add(dockerfileArchiveFilePath1);
		_dockerfileArchiveFilePaths.Add(dockerfileArchiveFilePath2);

		// Then
		Assert.NotEqual(dockerfileArchiveFilePath1, dockerfileArchiveFilePath2);
	}

	[Fact]
	public async Task IgnoredDockerfileIsCopiedToTarball()
	{
		// Given

		// This test ensures Dockerfiles in subdirectories are copied to the right paths
		// in the tarball, instead of ending up at the root directory:
		// https://github.com/testcontainers/testcontainers-dotnet/issues/1557.
		IImage image = new DockerImage("localhost/gb-berth", Guid.NewGuid().ToString("D"), string.Empty);

		SortedSet<string> actual = [];

		ReadOnlyDictionary<string, string> buildArguments = new(new Dictionary<string, string>());

		DockerfileArchive dockerfileArchive = new(null, "Assets/", "target/Dockerfile", image, buildArguments, NullLogger.Instance);

		string dockerfileArchiveFilePath = await dockerfileArchive.Tar(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		_dockerfileArchiveFilePaths.Add(dockerfileArchiveFilePath);

		// When
		FileStream tarOut = new(dockerfileArchiveFilePath, FileMode.Open, FileAccess.Read);
		await using (tarOut.ConfigureAwait(true))
		{
			using TarArchive tarIn = TarArchive.CreateInputTarArchive(tarOut, Encoding.Default);
			tarIn.ProgressMessageEvent += (_, entry, _) => actual.Add(entry.Name);
			tarIn.ListContents();
		}

		// Then
		Assert.Contains("target/Dockerfile", actual);
		Assert.DoesNotContain("Dockerfile", actual);
	}

	[Fact]
	public async Task ThrowsDockerfileDoesNotExist()
	{
		// Given
		string dockerfileDirectory = Directory.GetCurrentDirectory();

		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithDockerfile("Dockerfile")
			.WithDockerfileDirectory(dockerfileDirectory)
			.Build();

		// When
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Equal($"Dockerfile does not exist in '{Path.GetFullPath(dockerfileDirectory)}'.", exception.Message);
	}

	[Fact]
	public async Task ThrowsDockerfileDirectoryDoesNotExist()
	{
		// Given
		string dockerfileDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("D"));

		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithDockerfileDirectory(dockerfileDirectory)
			.Build();

		// When
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Equal($"Directory '{Path.GetFullPath(dockerfileDirectory)}' does not exist.", exception.Message);
	}

	[Fact]
	public async Task BuildsDockerScratchImage()
	{
		RuntimeSkips.IfNoScratchImages();

		// Given
		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithDockerfileDirectory("Assets/scratch/")
			.Build();

		// When
		Exception? exception = await Record.ExceptionAsync(() => imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.Null(exception);
		Assert.NotNull(imageFromDockerfileBuilder.Repository);
		Assert.NotNull(imageFromDockerfileBuilder.Tag);
		Assert.NotNull(imageFromDockerfileBuilder.FullName);
		Assert.Null(imageFromDockerfileBuilder.GetHostname());
	}

	[Theory]
	[InlineData("Dockerfile")]
	[InlineData("./Dockerfile")]
	[InlineData(".\\Dockerfile")]
	public async Task BuildsDockerAlpineImage(string dockerfile)
	{
		// Given
		IImage tag1 = new DockerImage(new DockerImage(string.Join("/", "localhost", "gb-berth", Guid.NewGuid().ToString("D"))));

		IImage tag2 = new DockerImage(new DockerImage(string.Join("/", "localhost", "gb-berth", Guid.NewGuid().ToString("D"))));

		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithName(tag1)
			.WithDockerfile(dockerfile)
			.WithDockerfileDirectory("Assets/")
			.WithDeleteIfExists(true)
			.WithCreateParameterModifier(parameterModifier => parameterModifier.Tags.Add(tag2.FullName))
			.Build();

		// When
		await imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		await imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.True(DockerCli.ResourceExists(DockerCli.DockerResource.Image, tag1.FullName));
		Assert.True(DockerCli.ResourceExists(DockerCli.DockerResource.Image, tag2.FullName));
		Assert.NotNull(imageFromDockerfileBuilder.Repository);
		Assert.NotNull(imageFromDockerfileBuilder.Tag);
		Assert.NotNull(imageFromDockerfileBuilder.FullName);
		Assert.Null(imageFromDockerfileBuilder.GetHostname());
	}

	[Fact]
	public async Task BuildTargetBuildsUpToExpectedTarget()
	{
		// Given
		TestLogger logger = new();

		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithDockerfileDirectory("Assets/target/")
			.WithTarget("build")
			.WithLogger(logger)
			.Build();

		// When
		await imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		// BuildKit logs the instructions of a stage, not its FROM line, so each stage has one instruction.
		Assert.Contains(logger.Logs, line => line.Contains("COPY Dockerfile /base", StringComparison.Ordinal));
		Assert.Contains(logger.Logs, line => line.Contains("COPY Dockerfile /build", StringComparison.Ordinal));
		Assert.DoesNotContain(logger.Logs, line => line.Contains("COPY Dockerfile /final", StringComparison.Ordinal));
	}

	[Fact(SkipType = typeof(RuntimeUnderTest), SkipWhen = nameof(RuntimeUnderTest.IsWslc), Skip = "wslc builds for the platform of its host only.")]
	public async Task BuildsImageForPlatform()
	{
		// Given
		IContainerRuntime runtime = RuntimeProvider.Get(null);

		VersionResponse versionResponse = await runtime.System.GetVersionAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Build the image for a platform other than the platform of the Docker host.
		// The Dockerfile does not run an instruction, which keeps the build
		// independent of an emulator such as QEMU.
		string platform = "arm64".Equals(versionResponse.Arch, StringComparison.OrdinalIgnoreCase) ? "linux/amd64" : "linux/arm64";

		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithDockerfileDirectory("Assets/platform/")
			.WithPlatform(platform)
			.Build();

		await imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// When
		ImageInspectResponse imageInspectResponse = await runtime.Images.InspectAsync(imageFromDockerfileBuilder.FullName, TestContext.Current.CancellationToken)
			.ConfigureAwait(true);

		// Then
		Assert.Equal(platform, string.Join("/", imageInspectResponse.Os, imageInspectResponse.Architecture));
	}

	[Fact]
	public async Task BuildFailureIncludesDetailedErrorMessage()
	{
		// Given
		IFutureDockerImage imageFromDockerfileBuilder = new ImageFromDockerfileBuilder()
			.WithDockerfileDirectory("Assets/buildFailure/")
			.Build();

		// When
		ImageBuildFailedException exception = await Assert.ThrowsAsync<ImageBuildFailedException>(() => imageFromDockerfileBuilder.CreateAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		// Then
		Assert.StartsWith("Docker image ", exception.Message, StringComparison.CurrentCulture);
		Assert.Contains(" has not been created.", exception.Message, StringComparison.CurrentCulture);
		// The docker command builds with BuildKit, which words the failed step differently than the classic builder.
		Assert.EndsWith("command-that-does-not-exist\" did not complete successfully: exit code: 127", exception.Message, StringComparison.CurrentCulture);
	}

	private sealed class TestLogger : ILogger
	{
		public IList<string> Logs { get; }
			= [];

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> Logs.Add(formatter(state, exception));

		public bool IsEnabled(LogLevel logLevel)
			=> true;

		public IDisposable BeginScope<TState>(TState state) where TState : notnull
			=> null!;
	}
}
