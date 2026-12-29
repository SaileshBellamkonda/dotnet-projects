// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders;

/// <inheritdoc cref="IDockerRegistryAuthenticationProvider" />
/// <remarks>
/// Initializes a new instance of the <see cref="CredsStoreProvider" /> class.
/// </remarks>
/// <param name="jsonElement">The JSON element that holds the Docker config credsStore node.</param>
/// <param name="logger">The logger.</param>
[method: PublicAPI]
internal sealed class CredsStoreProvider(JsonElement jsonElement, ILogger logger) : IDockerRegistryAuthenticationProvider
{
	private readonly JsonElement _rootElement = jsonElement.TryGetProperty("credsStore", out JsonElement credsStore) ? credsStore : default;

	private readonly ILogger _logger = logger;

	/// <summary>
	/// Initializes a new instance of the <see cref="CredsStoreProvider" /> class.
	/// </summary>
	/// <param name="jsonDocument">The JSON document that holds the Docker config credsStore node.</param>
	/// <param name="logger">The logger.</param>
	[PublicAPI]
	public CredsStoreProvider(JsonDocument jsonDocument, ILogger logger)
		: this(jsonDocument.RootElement, logger)
	{
	}

	/// <inheritdoc />
	public bool IsApplicable(string hostname) => !JsonValueKind.Undefined.Equals(_rootElement.ValueKind) && !string.IsNullOrEmpty(_rootElement.GetString());

	/// <inheritdoc />
	public IDockerRegistryAuthenticationConfiguration? GetAuthConfig(string hostname)
	{
		_logger.SearchingDockerRegistryCredential("CredsStore");

		if (!IsApplicable(hostname))
		{
			return null;
		}

		// IsApplicable has checked that the store name is not empty.
		string? credentialProviderOutput = DockerCredentialProcess.Get(_rootElement.GetString()!, hostname);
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
