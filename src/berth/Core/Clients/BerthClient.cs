// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

/// <inheritdoc cref="IBerthClient" />
internal sealed class BerthClient : IBerthClient
{
	public const string BERTH_LABEL = "gb.berth";

	public const string BERTH_LANG_LABEL = BERTH_LABEL + ".lang";

	public const string BERTH_VERSION_LABEL = BERTH_LABEL + ".version";

	public const string BERTH_SESSION_ID_LABEL = BERTH_LABEL + ".session-id";

	public const string BERTH_REUSE_HASH_LABEL = BERTH_LABEL + ".reuse-hash";

	public static readonly string Version = typeof(BerthClient).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

	private static readonly string _oSRootDirectory = Path.GetPathRoot(Directory.GetCurrentDirectory())!;

	private readonly DockerRegistryAuthenticationProvider _registryAuthenticationProvider;

	private readonly IBuildKitImageOperations _buildKitImageOperations;

	private readonly ILogger _logger;

	private readonly IContainerRuntime _runtime;

	/// <summary>
	/// Initializes a new instance of the <see cref="BerthClient" /> class.
	/// </summary>
	/// <param name="runtime">The container runtime.</param>
	/// <param name="logger">The logger.</param>
	public BerthClient(IContainerRuntime runtime, ILogger logger)
		: this(
			runtime,
			new DockerContainerOperations(runtime, logger),
			new DockerImageOperations(runtime, logger),
			new DockerNetworkOperations(runtime, logger),
			new DockerVolumeOperations(runtime, logger),
			new DockerSystemOperations(runtime, logger),
			new DockerRegistryAuthenticationProvider(logger),
			logger)
	{
	}

	private BerthClient(
		IContainerRuntime runtime,
		IDockerContainerOperations containerOperations,
		IDockerImageOperations imageOperations,
		IDockerNetworkOperations networkOperations,
		IDockerVolumeOperations volumeOperations,
		IDockerSystemOperations systemOperations,
		DockerRegistryAuthenticationProvider registryAuthenticationProvider,
		ILogger logger)
	{
		_registryAuthenticationProvider = registryAuthenticationProvider;
		_buildKitImageOperations = new BuildKitImageOperations(imageOperations, logger);
		_logger = logger;
		_runtime = runtime;
		Container = containerOperations;
		Image = imageOperations;
		Network = networkOperations;
		Volume = volumeOperations;
		System = systemOperations;
	}

	/// <inheritdoc />
	public IDockerContainerOperations Container { get; }

	/// <inheritdoc />
	public IDockerImageOperations Image { get; }

	/// <inheritdoc />
	public IDockerNetworkOperations Network { get; }

	/// <inheritdoc />
	public IDockerVolumeOperations Volume { get; }

	/// <inheritdoc />
	public IDockerSystemOperations System { get; }

	/// <inheritdoc />
	public bool IsRunningInsideDocker => File.Exists(Path.Combine(_oSRootDirectory, ".dockerenv"));

	/// <inheritdoc />
	public Task<long> GetContainerExitCodeAsync(string id, CancellationToken ct = default) => Container.GetExitCodeAsync(id, ct);

	/// <inheritdoc />
	public Task<(string Stdout, string Stderr)> GetContainerLogsAsync(string id, DateTime since = default, DateTime until = default, bool timestampsEnabled = true, CancellationToken ct = default)
	{
		DateTime unixEpoch = DateTime.UnixEpoch;

		if (default(DateTime).Equals(since))
		{
			since = unixEpoch;
		}

		if (default(DateTime).Equals(until))
		{
			until = unixEpoch;
		}

		return Container.GetLogsAsync(id, since.ToUniversalTime().Subtract(unixEpoch), until.ToUniversalTime().Subtract(unixEpoch), timestampsEnabled, ct);
	}

	/// <inheritdoc />
	public async Task StartAsync(string id, CancellationToken ct = default)
	{
		if (await Container.ExistsWithIdAsync(id, ct)
					.ConfigureAwait(false))
		{
			await Container.StartAsync(id, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task StopAsync(string id, CancellationToken ct = default)
	{
		if (await Container.ExistsWithIdAsync(id, ct)
					.ConfigureAwait(false))
		{
			await Container.StopAsync(id, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task PauseAsync(string id, CancellationToken ct = default)
	{
		if (await Container.ExistsWithIdAsync(id, ct)
					.ConfigureAwait(false))
		{
			await Container.PauseAsync(id, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task UnpauseAsync(string id, CancellationToken ct = default)
	{
		if (await Container.ExistsWithIdAsync(id, ct)
					.ConfigureAwait(false))
		{
			await Container.UnpauseAsync(id, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task RemoveAsync(string id, CancellationToken ct = default)
	{
		if (await Container.ExistsWithIdAsync(id, ct)
					.ConfigureAwait(false))
		{
			try
			{
				await Container.RemoveAsync(id, ct)
					.ConfigureAwait(false);
			}
			catch (DockerApiException e) when (e.Message.Contains($"removal of container {id} is already in progress", StringComparison.Ordinal))
			{
			}
		}
	}

	/// <inheritdoc />
	public async Task<IAsyncDisposable?> StartAsync(string id, IOutputConsumer outputConsumer, CancellationToken ct = default)
	{
		if (!outputConsumer.Enabled)
		{
			await StartAsync(id, ct)
				.ConfigureAwait(false);

			return null;
		}

		return await Container.ExistsWithIdAsync(id, ct).ConfigureAwait(false)
			? await Container.StartWithOutputAsync(id, outputConsumer, ct).ConfigureAwait(false)
			: null;
	}

	/// <inheritdoc />
	public Task<ExecResult> ExecAsync(string id, IList<string> command, CancellationToken ct = default) => Container.ExecAsync(id, command, ct);

	/// <inheritdoc />
	public async Task CopyAsync(string id, IResourceMapping resourceMapping, CancellationToken ct = default)
	{
		if (Directory.Exists(resourceMapping.Source))
		{
			await CopyAsync(id, new DirectoryInfo(resourceMapping.Source), resourceMapping.Target, resourceMapping.UserId, resourceMapping.GroupId, resourceMapping.FileMode, ct)
				.ConfigureAwait(false);

			return;
		}

		if (File.Exists(resourceMapping.Source))
		{
			await CopyAsync(id, new FileInfo(resourceMapping.Source), resourceMapping.Target, resourceMapping.UserId, resourceMapping.GroupId, resourceMapping.FileMode, ct)
				.ConfigureAwait(false);

			return;
		}

		TarOutputMemoryStream tarOutputMemStream = new(_logger);
		await using (tarOutputMemStream.ConfigureAwait(false))
		{
			await tarOutputMemStream.AddAsync(resourceMapping, ct)
				.ConfigureAwait(false);

			tarOutputMemStream.Close();
			tarOutputMemStream.Seek(0, SeekOrigin.Begin);

			await Container.ExtractArchiveToContainerAsync(id, "/", tarOutputMemStream, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task CopyAsync(string id, DirectoryInfo source, string target, uint uid, uint gid, UnixFileModes fileMode, CancellationToken ct = default)
	{
		TarOutputMemoryStream tarOutputMemStream = new(target, _logger);
		await using (tarOutputMemStream.ConfigureAwait(false))
		{
			await tarOutputMemStream.AddAsync(source, true, uid, gid, fileMode, ct)
				.ConfigureAwait(false);

			tarOutputMemStream.Close();
			tarOutputMemStream.Seek(0, SeekOrigin.Begin);

			await Container.ExtractArchiveToContainerAsync(id, "/", tarOutputMemStream, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task CopyAsync(string id, FileInfo source, string target, uint uid, uint gid, UnixFileModes fileMode, CancellationToken ct = default)
	{
		TarOutputMemoryStream tarOutputMemStream = new(target, _logger);
		await using (tarOutputMemStream.ConfigureAwait(false))
		{
			await tarOutputMemStream.AddAsync(source, uid, gid, fileMode, ct)
				.ConfigureAwait(false);

			tarOutputMemStream.Close();
			tarOutputMemStream.Seek(0, SeekOrigin.Begin);

			await Container.ExtractArchiveToContainerAsync(id, "/", tarOutputMemStream, ct)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	public async Task<byte[]> ReadFileAsync(string id, string filePath, CancellationToken ct = default)
	{
		Stream tarStream;

		string containerPath = Unix.Instance.NormalizePath(filePath);

		try
		{
			tarStream = await Container.GetArchiveFromContainerAsync(id, containerPath, ct)
				.ConfigureAwait(false);
		}
		catch (DockerApiException e) when (e.StatusCode == HttpStatusCode.NotFound)
		{
			throw new FileNotFoundException(null, Path.GetFileName(containerPath), e);
		}

		TarInputStream tarInputStream = new(tarStream, Encoding.Default);
		await using (tarInputStream.ConfigureAwait(false))
		{
			tarInputStream.IsStreamOwner = true;

			TarEntry entry = await tarInputStream.GetNextEntryAsync(ct)
					.ConfigureAwait(false);

			if (entry.IsDirectory)
			{
				throw new InvalidOperationException("Cannot read from a directory. Use a file instead.");
			}

			byte[] readBytes = new byte[entry.Size];

			_ = await tarInputStream.ReadAsync(readBytes, ct)
				.ConfigureAwait(false);

			return readBytes;
		}
	}

	/// <inheritdoc />
	public async Task<string> RunAsync(IContainerConfiguration configuration, CancellationToken ct = default)
	{
		ImageInspectResponse? cachedImage;

		await SessionCleanup.StartAsync(configuration.SessionId, _runtime, configuration.Logger, ct)
			.ConfigureAwait(false);

		try
		{
			cachedImage = await Image.ByIdAsync(configuration.Image.FullName, ct)
				.ConfigureAwait(false);
		}
		catch (DockerImageNotFoundException)
		{
			cachedImage = null;
		}

		if (configuration.ImagePullPolicy(cachedImage))
		{
			await PullImageAsync(configuration.Image, ct)
				.ConfigureAwait(false);
		}

		string id;

		try
		{
			id = await Container.RunAsync(configuration, ct)
				.ConfigureAwait(false);
		}
		catch (DockerImageNotFoundException) when (cachedImage is not null && configuration.ImagePullPolicy(null))
		{
			// nerdctl finds an image by its digest under another reference, but creates from the pulled one only.
			await PullImageAsync(configuration.Image, ct)
				.ConfigureAwait(false);

			id = await Container.RunAsync(configuration, ct)
				.ConfigureAwait(false);
		}

		// A runtime that cannot connect later has been given the network when the container was created.
		if (!_runtime.Capabilities.HasFlag(RuntimeCapabilities.NetworksAtCreationOnly)
				&& configuration.Networks.Any() && PortForwardingContainer.Instance != null && ContainerStates.Running.Equals(PortForwardingContainer.Instance.State))
		{
			await Network.ConnectAsync("bridge", id, ct)
				.ConfigureAwait(false);
		}

		if (configuration.ResourceMappings.Any())
		{
			await Task.WhenAll(configuration.ResourceMappings.Select(resourceMapping => CopyAsync(id, resourceMapping, ct)))
				.ConfigureAwait(false);
		}

		return id;
	}

	/// <inheritdoc />
	public Task<string> BuildAsync(IImageFromDockerfileConfiguration configuration, CancellationToken ct = default)
	{
		if (configuration is IBuildKitImageFromDockerfileConfiguration buildKitConfiguration)
		{
			return BuildAsync(_buildKitImageOperations, buildKitConfiguration, ct);
		}
		else
		{
			return BuildAsync(Image, configuration, ct);
		}
	}

	/// <inheritdoc />
	public async Task PullImageAsync(IImage image, CancellationToken ct = default)
	{
		string? dockerRegistryServerAddress = image.GetHostname();

		if (dockerRegistryServerAddress == null)
		{
			// https://hub.docker.com/_/scratch.
			if ("scratch".Equals(image.Repository, StringComparison.OrdinalIgnoreCase))
			{
				return;
			}

			SystemInfoResponse info = await System.GetInfoAsync(ct)
				.ConfigureAwait(false);

			dockerRegistryServerAddress = info.IndexServerAddress;
		}

		IDockerRegistryAuthenticationConfiguration authConfig = _registryAuthenticationProvider.GetAuthConfig(dockerRegistryServerAddress);

		await Image.CreateAsync(image, authConfig, ct)
			.ConfigureAwait(false);
	}

	/// <summary>
	/// Builds a Docker image from a Dockerfile.
	/// </summary>
	/// <typeparam name="TConfiguration">The Dockerfile configuration type.</typeparam>
	/// <param name="imageBuildOperations">The image builder that builds the Docker image.</param>
	/// <param name="configuration">The Dockerfile configuration.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the Docker image has been built, returning the full Docker image name.</returns>
	private async Task<string> BuildAsync<TConfiguration>(IImageBuildOperations<TConfiguration> imageBuildOperations, TConfiguration configuration, CancellationToken ct = default)
		where TConfiguration : IImageFromDockerfileConfiguration
	{
		await SessionCleanup.StartAsync(configuration.SessionId, _runtime, configuration.Logger, ct)
			.ConfigureAwait(false);

		ImageBuildParameters buildParameters = imageBuildOperations.GetBuildParameters(configuration);

		DockerfileArchive? dockerfileArchive = await PrepareBuildAsync(configuration, buildParameters, ct)
			.ConfigureAwait(false);

		if (dockerfileArchive != null)
		{
			_ = await imageBuildOperations.BuildAsync(configuration, buildParameters, dockerfileArchive, ct)
				.ConfigureAwait(false);
		}

		return configuration.Image.FullName;
	}

	/// <summary>
	/// Creates the build context of the Docker image build.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The base images are pulled from the test host. The image builder resolves them
	/// itself, but it does not have access to the Docker configuration of the test
	/// host, so its Docker credentials and credential helpers would not apply.
	/// </para>
	/// <para>
	/// A base image that does not declare a platform (<c>FROM --platform</c>) is
	/// pulled for the platform the image build targets. Otherwise, the Docker
	/// daemon resolves it for the platform of the test host, which does not
	/// necessarily match the platform of the image build. This does not apply to
	/// an image build that targets multiple platforms, because the Docker daemon
	/// pulls an image for a single platform only.
	/// </para>
	/// <para>
	/// See <see cref="DockerfileArchive.GetBaseImages" /> for a base image that
	/// declares a platform with a variable.
	/// </para>
	/// </remarks>
	/// <param name="configuration">The Dockerfile configuration.</param>
	/// <param name="buildParameters">The image build parameters.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the build context has been created, returning the tar archive, or <c>null</c> if the image build policy does not build the image.</returns>
	private async Task<DockerfileArchive?> PrepareBuildAsync(IImageFromDockerfileConfiguration configuration, ImageBuildParameters buildParameters, CancellationToken ct = default)
	{
		ImageInspectResponse? cachedImage;

		try
		{
			cachedImage = await Image.ByIdAsync(configuration.Image.FullName, ct)
				.ConfigureAwait(false);
		}
		catch (DockerImageNotFoundException)
		{
			cachedImage = null;
		}

		if (!configuration.ImageBuildPolicy(cachedImage))
		{
			return null;
		}

		DockerfileArchive dockerfileArchive = new(
			configuration.ContextDirectory,
			configuration.DockerfileDirectory,
			configuration.Dockerfile,
			configuration.Image,
			configuration.BuildArguments,
			_logger);

		// The image build targets a single platform or a comma-separated
		// list of platforms.
		string? platforms = buildParameters.Platform;

		// The base images pull for the single platform the image build targets.
		// A multi-platform build pulls them for the platform of the Docker host.
		string? targetPlatform = string.IsNullOrEmpty(platforms) || platforms.Contains(',', StringComparison.Ordinal) ? null : platforms;

		IEnumerable<IImage> baseImages = dockerfileArchive.GetBaseImages(targetPlatform);

		await PullImagesAsync(baseImages, ct)
			.ConfigureAwait(false);

		return dockerfileArchive;
	}

	/// <summary>
	/// Pulls the images that are not present on the Docker host.
	/// </summary>
	/// <param name="images">The images to pull.</param>
	/// <param name="ct">Cancellation token.</param>
	/// <returns>Task that completes when the images have been pulled.</returns>
	private async Task PullImagesAsync(IEnumerable<IImage> images, CancellationToken ct = default)
	{
		IImage[] requestedImages = [.. images];

		FilterByProperty filters = requestedImages.Aggregate(new FilterByProperty(), (dictionary, image) => dictionary.Add("reference", image.FullName));

		IEnumerable<ImagesListResponse> cachedImages = await Image.GetAllAsync(filters, ct)
			.ConfigureAwait(false);

		HashSet<string> repositoryTags = [.. cachedImages.SelectMany(image => image.RepoTags ?? Array.Empty<string>())];

		IEnumerable<IImage> uncachedImages = requestedImages.Where(image => !repositoryTags.Contains(image.FullName));

		await Task.WhenAll(uncachedImages.Select(image => PullImageAsync(image, ct)))
			.ConfigureAwait(false);
	}
}
