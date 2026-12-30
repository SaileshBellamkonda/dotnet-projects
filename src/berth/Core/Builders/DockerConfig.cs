// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders;

/// <summary>
/// Represents a Docker config.
/// </summary>
internal sealed class DockerConfig
{
	private static readonly string _userProfileDockerConfigDirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".docker");

	private readonly ICustomConfiguration[] _customConfigurations;

	private readonly string _dockerConfigDirectoryPath;

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerConfig" /> class.
	/// </summary>
	[PublicAPI]
	public DockerConfig()
		: this(EnvironmentConfiguration.Instance, PropertiesFileConfiguration.Instance)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DockerConfig" /> class.
	/// </summary>
	/// <param name="customConfigurations">A list of custom configurations.</param>
	[PublicAPI]
	public DockerConfig(params ICustomConfiguration[] customConfigurations)
	{
		_customConfigurations = customConfigurations;
		_dockerConfigDirectoryPath = GetDockerConfig();
		FullName = Path.Combine(_dockerConfigDirectoryPath, "config.json");
	}

	/// <summary>
	/// Gets the <see cref="DockerConfig" /> instance.
	/// </summary>
	public static DockerConfig Instance { get; }
		= new DockerConfig();

	/// <inheritdoc cref="FileSystemInfo.Exists" />
	public bool Exists => File.Exists(FullName);

	/// <inheritdoc cref="FileSystemInfo.FullName" />
	public string FullName { get; }

	/// <summary>
	/// Parses the Docker config file.
	/// </summary>
	/// <returns>A <see cref="JsonDocument" /> representing the Docker config.</returns>
	public JsonDocument Parse()
	{
		using FileStream dockerConfigFileStream = File.OpenRead(FullName);
		return JsonDocument.Parse(dockerConfigFileStream);
	}

	/// <summary>
	/// Gets the current Docker endpoint.
	/// </summary>
	/// <remarks>
	/// See the Docker CLI implementation <a href="https://github.com/docker/cli/blob/v25.0.0/cli/command/cli.go#L364-L390">comments</a>.
	/// Executes a command equivalent to <c>docker context inspect --format {{.Endpoints.docker.Host}}</c>.
	/// </remarks>
	/// A <see cref="Uri" /> representing the current Docker endpoint if available; otherwise, <c>null</c>.
	public Uri GetCurrentEndpoint()
	{
		const string defaultDockerContext = "default";

		Uri? dockerHost = GetDockerHost();
		if (dockerHost != null)
		{
			return dockerHost;
		}

		string? dockerContext = GetCurrentContext();
		if (string.IsNullOrEmpty(dockerContext) || defaultDockerContext.Equals(dockerContext, StringComparison.Ordinal))
		{
			return RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? new Uri("npipe://./pipe/docker_engine") : new Uri("unix:///var/run/docker.sock");
		}

		string dockerContextHash = GetDockerContextHash(dockerContext);

		string metaFilePath = Path.Combine(_dockerConfigDirectoryPath, "contexts", "meta", dockerContextHash, "meta.json");

		try
		{
			using FileStream metaFileStream = File.OpenRead(metaFilePath);
			DockerContextMeta? meta = JsonSerializer.Deserialize(metaFileStream, SourceGenerationContext.Default.DockerContextMeta);
			// A null document throws here, which the last catch below reports.
			string? host = meta!.Endpoints?.Docker?.Host;

			if (string.IsNullOrEmpty(host))
			{
				throw new DockerConfigurationException($"The Docker host is null or empty in '{metaFilePath}' (JSONPath: Endpoints.docker.Host).");
			}

			return new Uri(host.Replace("npipe:////./", "npipe://./", StringComparison.Ordinal));
		}
		catch (Exception e) when (e is DirectoryNotFoundException or FileNotFoundException)
		{
			throw new DockerConfigurationException($"The Docker context '{dockerContext}' does not exist.", e);
		}
		catch (Exception e) when (e is not DockerConfigurationException)
		{
			throw new DockerConfigurationException($"The Docker context '{dockerContext}' failed to load from '{metaFilePath}'.", e);
		}
	}

	private static string GetDockerContextHash(string dockerContext)
	{
		byte[] dockerContextBytes = Encoding.Default.GetBytes(dockerContext);

		return Convert.ToHexStringLower(SHA256.HashData(dockerContextBytes));
	}

	[CanBeNull]
	private string? GetCurrentContext()
	{
		string? dockerContext = GetDockerContext();
		if (!string.IsNullOrEmpty(dockerContext))
		{
			return dockerContext;
		}

		if (!Exists)
		{
			return null;
		}

		using JsonDocument dockerConfigJsonDocument = Parse();
		if (dockerConfigJsonDocument.RootElement.TryGetProperty("currentContext", out JsonElement currentContext) && currentContext.ValueKind == JsonValueKind.String)
		{
			return currentContext.GetString();
		}
		else
		{
			return null;
		}
	}

	private string GetDockerConfig()
	{
		string? dockerConfigDirectoryPath = _customConfigurations.Select(customConfiguration => customConfiguration.GetDockerConfig()).FirstOrDefault(dockerConfig => !string.IsNullOrEmpty(dockerConfig));
		return dockerConfigDirectoryPath ?? _userProfileDockerConfigDirectoryPath;
	}

	[CanBeNull]
	private Uri? GetDockerHost() => _customConfigurations.Select(customConfiguration => customConfiguration.GetDockerHost()).FirstOrDefault(dockerHost => dockerHost != null);

	[CanBeNull]
	private string? GetDockerContext() => _customConfigurations.Select(customConfiguration => customConfiguration.GetDockerContext()).FirstOrDefault(dockerContext => !string.IsNullOrEmpty(dockerContext));

	[method: JsonConstructor]
	internal sealed class DockerContextMeta(DockerConfig.DockerContextMetaEndpoints? endpoints)
	{
		[JsonPropertyName("Endpoints")]
		public DockerContextMetaEndpoints? Endpoints { get; } = endpoints;
	}

	[method: JsonConstructor]
	internal sealed class DockerContextMetaEndpoints(DockerConfig.DockerContextMetaEndpointsDocker? docker)
	{
		[JsonPropertyName("docker")]
		public DockerContextMetaEndpointsDocker? Docker { get; } = docker;
	}

	[method: JsonConstructor]
	internal sealed class DockerContextMetaEndpointsDocker(string? host)
	{
		[JsonPropertyName("Host")]
		public string? Host { get; } = host;
	}
}
