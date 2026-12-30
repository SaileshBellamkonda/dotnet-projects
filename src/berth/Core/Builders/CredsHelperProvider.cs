// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders;

/// <inheritdoc cref="IDockerRegistryAuthenticationProvider" />
/// <remarks>
/// Initializes a new instance of the <see cref="CredsHelperProvider" /> class.
/// </remarks>
/// <param name="jsonElement">The JSON element that holds the Docker config credsHelper node.</param>
/// <param name="logger">The logger.</param>
[method: PublicAPI]
internal sealed class CredsHelperProvider(JsonElement jsonElement, ILogger logger) : IDockerRegistryAuthenticationProvider
{
	private readonly JsonElement _rootElement = jsonElement.TryGetProperty("credHelpers", out JsonElement credHelpers) ? credHelpers : default;

	private readonly ILogger _logger = logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="CredsHelperProvider" /> class.
	/// </summary>
	/// <param name="jsonDocument">The JSON document that holds the Docker config credsHelper node.</param>
	/// <param name="logger">The logger.</param>
	[PublicAPI]
	public CredsHelperProvider(JsonDocument jsonDocument, ILogger logger)
		: this(jsonDocument.RootElement, logger)
	{
	}

	/// <inheritdoc />
	public bool IsApplicable(string hostname) => !JsonValueKind.Undefined.Equals(_rootElement.ValueKind) && !JsonValueKind.Null.Equals(_rootElement.ValueKind) && _rootElement.EnumerateObject().Any(property => Base64Provider.HasDockerRegistryName(property, hostname));

	/// <inheritdoc />
	public IDockerRegistryAuthenticationConfiguration? GetAuthConfig(string hostname)
	{
		_logger.SearchingDockerRegistryCredential("CredHelpers");

		if (!IsApplicable(hostname))
		{
			return null;
		}

		JsonProperty registryEndpointProperty = _rootElement.EnumerateObject().LastOrDefault(property => Base64Provider.HasDockerRegistryName(property, hostname));

		if (!JsonValueKind.String.Equals(registryEndpointProperty.Value.ValueKind))
		{
			return null;
		}

		string? credentialHelper = registryEndpointProperty.Value.GetString();

		if (string.IsNullOrEmpty(credentialHelper))
		{
			return null;
		}

		string? credentialProviderOutput = DockerCredentialProcess.Get(credentialHelper, hostname);
		if (string.IsNullOrEmpty(credentialProviderOutput))
		{
			return null;
		}

		JsonElement credential;

		try
		{
			credential = JsonDocument.Parse(credentialProviderOutput).RootElement;
		}
		catch (JsonException)
		{
			return null;
		}

		_logger.DockerRegistryCredentialFound(hostname);
		return new DockerRegistryAuthenticationConfiguration(hostname, credential);
	}
}
