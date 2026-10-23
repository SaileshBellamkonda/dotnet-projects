// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// The configuration data of the Acme package, a stand-in for a package outside NetTiller: the config family of its platform, the switches that send other device type names to its families, its volatile-line rules, its secret-line rule and its
/// stateful secret-line rule, contributed through the public verbs of NetTiller.Core from the verb that adds its driver.
/// </summary>
/// <remarks>
/// <para>
/// A package author copies this shape. The verb that adds the driver (<see cref="AddAcmeDrivers"/>) is an extension method on <see cref="IDriversBuilder"/> and opens the configuration-rules scope, as the driver verbs of the vendor packages do, so the
/// data reaches the normalizer and the redaction of the container that the package is registered with, and no other. The scope takes the verbs of NetTiller.Core: <see cref="ConfigBuilderExtensions.AddConfigFamilyName"/>, <see cref="ConfigBuilderExtensions.AddConfigFamilyPrefix"/>,
/// <see cref="ConfigBuilderExtensions.AddFamilyVolatileLineRule"/>, <see cref="ConfigBuilderExtensions.AddSecretLineRule"/> and <see cref="ConfigBuilderExtensions.AddStatefulSecretLineRule"/>. The package needs no <c>InternalsVisibleTo</c> grant for any of it.
/// </para>
/// </remarks>
internal static class AcmeConfigData
{
	/// <summary>The name of the config family of the Acme platform.</summary>
	internal const string FAMILY = "acme_os";

	/// <summary>The name of the second config family of the package, which a device type name and a prefix are switched to.</summary>
	internal const string EDGE_FAMILY = "acme_edge";

	/// <summary>The device type name that is switched to the second family: a name no platform description covers.</summary>
	internal const string LEGACY_DEVICE_TYPE = "acme_legacy";

	/// <summary>The prefix of the device type names that are switched to the second family.</summary>
	internal const string EDGE_PREFIX = "acme_edge";

	/// <summary>The pattern of the line that the device of the first family rewrites on every read.</summary>
	internal const string HEARTBEAT_PATTERN = @"^acme-heartbeat \d+$";

	/// <summary>The pattern of the line that the device of the second family rewrites on every read.</summary>
	internal const string EDGE_STAMP_PATTERN = @"^acme-edge-stamp \d+$";

	/// <summary>The pattern of the line that carries the seal, a secret that the built-in rules do not know.</summary>
	internal const string SEAL_PATTERN = @"^acme-seal\s+(?<secret>\S+)$";

	/// <summary>The name of the stateful rule that masks the entries of the vault block.</summary>
	internal const string VAULT_RULE = "acme-vault-entries";

	/// <summary>Gets the stateful rule of the package: it masks the value of an indented <c>entry</c> line while the vault block is open.</summary>
	/// <value>The rule; it is a static property, so that the verb adds the same rule each time.</value>
	internal static StatefulSecretLineRule VaultRule { get; } = new(VAULT_RULE, static () => new VaultScan());

	/// <summary>Adds the Acme driver to the drivers scope and the configuration data of the package to the configuration rules.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	internal static IDriversBuilder AddAcmeDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(AcmeVerbs.OWNER, new DriverDefinition("Acme", AcmePlatform.Descriptor, static _ => new AcmeDriver()));
		_ = drivers.ConfigureConfigRules(static rules => _ = rules
			.AddConfigFamilyName(LEGACY_DEVICE_TYPE, ConfigFamilyId.FromName(EDGE_FAMILY))
			.AddConfigFamilyPrefix(EDGE_PREFIX, ConfigFamilyId.FromName(EDGE_FAMILY))
			.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(ConfigFamilyId.FromName(FAMILY), HEARTBEAT_PATTERN, "The Acme device counts its heartbeats in the configuration."))
			.AddFamilyVolatileLineRule(new FamilyVolatileLineRule(ConfigFamilyId.FromName(EDGE_FAMILY), EDGE_STAMP_PATTERN, "The Acme edge device stamps its configuration on every read."))
			.AddSecretLineRule(new SecretLineRule(SEAL_PATTERN, "The Acme device prints its seal in the clear."))
			.AddStatefulSecretLineRule(VaultRule));
		return drivers;
	}

	/// <summary>The state of the vault rule for one redaction call: whether the block that the last line of indentation zero opened is the vault block.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the factory of the rule.")]
	private sealed class VaultScan : IStatefulSecretLineScan
	{
		private const string ENTRY = "entry ";

		private bool _inVault;

		/// <inheritdoc/>
		public void Observe(string line, int indent)
		{
			if (indent == 0)
			{
				_inVault = string.Equals(line.TrimEnd(), "section vault", StringComparison.Ordinal);
			}
		}

		/// <inheritdoc/>
		public string Redact(string line, int indent)
		{
			if (!_inVault || indent == 0 || !line.AsSpan(indent).StartsWith(ENTRY, StringComparison.Ordinal))
			{
				return line;
			}

			return string.Equals(line[(indent + ENTRY.Length)..], ConfigRedactor.MASK, StringComparison.Ordinal) ? line : line[..(indent + ENTRY.Length)] + ConfigRedactor.MASK;
		}
	}
}
