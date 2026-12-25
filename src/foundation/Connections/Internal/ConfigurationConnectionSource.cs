// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Connections.Internal;

/// <summary>The connections that the configuration defines, read anew on each lookup so that a reload applies.</summary>
/// <param name="configuration">The configuration that holds the <c>Connections</c> section.</param>
/// <param name="guards">The guarded connection types that step libraries registered.</param>
internal sealed class ConfigurationConnectionSource(IConfiguration configuration, IEnumerable<GuardedConnectionType> guards) : IConnectionSource
{
	private const string TYPE = "Type";

	private const string ALLOWED_STEPS = "AllowedSteps";

	private readonly GuardedConnectionType[] _guards = [.. guards];

	/// <inheritdoc />
	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(name);
		cancellationToken.ThrowIfCancellationRequested();

		// A look through the children, so that a name with a ':' cannot reach below a connection
		IConfigurationSection? section = configuration.GetSection("Connections").GetChildren()
			.FirstOrDefault(child => string.Equals(child.Key, name, StringComparison.OrdinalIgnoreCase));
		return ValueTask.FromResult(section is null ? null : Define(section));
	}

	private ConnectionDefinition Define(IConfigurationSection section)
	{
		string? type = section[TYPE];
		if (string.IsNullOrWhiteSpace(type))
		{
			throw new InvalidOperationException($"The connection '{section.Key}' has no {TYPE}.");
		}

		IConfigurationSection allowed = section.GetSection(ALLOWED_STEPS);
		if (!string.IsNullOrEmpty(allowed.Value))
		{
			// Read as no list, a single value would admit every step
			throw new InvalidOperationException($"{ALLOWED_STEPS} of the connection '{section.Key}' has to be a list.");
		}

		Dictionary<string, string> settings = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string key, string? value) in section.AsEnumerable(makePathsRelative: true))
		{
			string first = key.Split(':', 2)[0];
			if (value is not null && !first.Equals(TYPE, StringComparison.OrdinalIgnoreCase) && !first.Equals(ALLOWED_STEPS, StringComparison.OrdinalIgnoreCase))
			{
				settings[key] = value;
			}
		}

		return new ConnectionDefinition
		{
			Name = section.Key,
			Type = type,
			Settings = settings,
			AllowedSteps = [.. allowed.GetChildren().Select(static step => step.Value ?? string.Empty)],
			OwnerStepPrefixes = [.. _guards.Where(guard => string.Equals(guard.Type, type, StringComparison.OrdinalIgnoreCase)).SelectMany(static guard => guard.OwnerStepPrefixes)],
		};
	}
}
