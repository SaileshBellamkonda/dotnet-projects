// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Reads settings that are given as <c>secret:</c> references, before the host is built.</summary>
/// <remarks>
/// The notification adapters take their secrets as option values and resolve nothing themselves, so the host resolves them.
/// A secret written out in a setting is refused, so that a settings file cannot hold one unnoticed.
/// </remarks>
internal sealed class SecretSettings : IAsyncDisposable
{
	private const string MARKER = "secret:";

	private const string DEFINITION_NAME = "opsrotaplus-host";

	private readonly ServiceProvider _services;

	private readonly IConnectionSecrets _secrets;

	public SecretSettings(IConfiguration configuration)
	{
		// A provider of its own: the values are needed while the services of the host are still being registered.
		_services = new ServiceCollection().AddSingleton(configuration).AddConnectionSecrets().BuildServiceProvider();
		_secrets = _services.GetRequiredService<IConnectionSecrets>();
	}

	/// <summary>Reads one setting that must be a reference.</summary>
	/// <returns>The secret, or <see langword="null"/> when the setting is absent or blank.</returns>
	/// <exception cref="InvalidOperationException">The setting holds a value that is not a reference.</exception>
	public async Task<string?> ReadAsync(IConfigurationSection setting, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(setting.Value))
		{
			return null;
		}

		if (!setting.Value.StartsWith(MARKER, StringComparison.Ordinal))
		{
			// The value stays out of the message: it may be the secret itself.
			throw new InvalidOperationException($"{setting.Path} must be a 'secret:<scheme>:<reference>' value, such as secret:env:NAME, not the secret itself.");
		}

		return await ResolveAsync(setting.Path, setting.Value, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Resolves a value that may be a reference or the value itself, as a connection string may.</summary>
	public async Task<string> ResolveAsync(string path, string value, CancellationToken cancellationToken = default)
	{
		ConnectionDefinition definition = new()
		{
			Name = DEFINITION_NAME,
			Type = DEFINITION_NAME,
			Settings = new Dictionary<string, string> { ["Value"] = value },
		};

		try
		{
			return await _secrets.ReadAsync(definition, "Value", cancellationToken).ConfigureAwait(false) ?? string.Empty;
		}
		catch (ConnectionException exception)
		{
			throw new InvalidOperationException($"{path} names a secret that cannot be read.", exception);
		}
	}

	public ValueTask DisposeAsync() => _services.DisposeAsync();
}
