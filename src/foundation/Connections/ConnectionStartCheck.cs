// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Authentication;
using GoldBull.Connections.Pipeline;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Connections;

/// <summary>What the host validates at start so that <see cref="ConnectionStartCheck"/> runs. It has nothing to set.</summary>
internal sealed class ConnectionStartOptions;

/// <summary>Stops the host when a connection of the configuration names an authentication kind that nothing answers to.</summary>
/// <param name="configuration">The configuration that holds the connections.</param>
/// <param name="authenticators">The registered kinds.</param>
internal sealed class ConnectionStartCheck(IConfiguration configuration, ConnectionAuthenticators authenticators) : IValidateOptions<ConnectionStartOptions>
{
	private const int MAX_KIND_LENGTH = 32;

	private static readonly string[] s_checked = ["Limits", "Timeout", "Retry", "RateLimit"];

	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, ConnectionStartOptions options)
	{
		List<string> failures = [];
		foreach (IConfigurationSection connection in configuration.GetSection("Connections").GetChildren())
		{
			// Either text can be anything, a pasted secret included, so it is named only when it looks like a name
			string shownName = new ConnectionException(connection.Key, ConnectionFailureReason.UnknownAuthentication).ConnectionName;
			CheckProxy(connection, shownName, failures);
			CheckLimits(connection, shownName, failures);

			string? kind = connection["Auth:Kind"];
			if (kind is not null && !authenticators.Has(kind))
			{
				string shownKind = kind.Length is > 0 and <= MAX_KIND_LENGTH && kind.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')
					? kind
					: "(invalid kind)";
				failures.Add($"The connection '{shownName}' names the unknown authentication kind '{shownKind}'.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	// As ConnectionNetwork reads them, so that a proxy it would refuse at the first use stops the host
	private static void CheckProxy(IConfigurationSection connection, string shownName, List<string> failures)
	{
		if (connection["Network:Proxy"] is not { Length: > 0 } proxy)
		{
			return;
		}

		if (!bool.TryParse(connection["Network:ProxyEnforcesAddressPolicy"], out bool enforces)
			|| !enforces
			|| !Uri.TryCreate(proxy, UriKind.Absolute, out Uri? address)
			|| (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps))
		{
			failures.Add($"The connection '{shownName}' names a proxy that is not an http or https address with 'Network:ProxyEnforcesAddressPolicy' true.");
		}
	}

	private static void CheckLimits(IConfigurationSection connection, string shownName, List<string> failures)
	{
		// A name that no definition can have stops at its lookup
		if (shownName != connection.Key)
		{
			return;
		}

		try
		{
			_ = ConnectionLimits.MaxResponseBytes(shownName, connection[ConnectionLimits.MAX_RESPONSE_BYTES]);

			ConnectionDefinition limits = new()
			{
				Name = shownName,
				Type = "limits",
				Settings = connection.AsEnumerable(makePathsRelative: true)
					.Where(static setting => setting.Value is not null && s_checked.Contains(setting.Key.Split(':')[0], StringComparer.OrdinalIgnoreCase))
					.ToDictionary(static setting => setting.Key, static setting => setting.Value!),
			};

			_ = ConnectionResilience.Read(limits);

			// Reads the limits as a client does; they do not depend on the address
			using RequestCheckHandler checks = new(limits, new Uri("https://limits.invalid/"));
		}
		catch (InvalidOperationException exception)
		{
			failures.Add(exception.Message);
		}
	}
}
