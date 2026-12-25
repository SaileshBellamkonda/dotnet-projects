// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections.Authentication;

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

	/// <inheritdoc />
	public ValidateOptionsResult Validate(string? name, ConnectionStartOptions options)
	{
		List<string> failures = [];
		foreach (IConfigurationSection connection in configuration.GetSection("Connections").GetChildren())
		{
			string? kind = connection["Auth:Kind"];
			if (kind is not null && !authenticators.Has(kind))
			{
				// Either text can be anything, a pasted secret included, so it is named only when it looks like a name
				string shownName = new ConnectionException(connection.Key, ConnectionFailureReason.UnknownAuthentication).ConnectionName;
				string shownKind = kind.Length is > 0 and <= MAX_KIND_LENGTH && kind.All(static character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-')
					? kind
					: "(invalid kind)";
				failures.Add($"The connection '{shownName}' names the unknown authentication kind '{shownKind}'.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
