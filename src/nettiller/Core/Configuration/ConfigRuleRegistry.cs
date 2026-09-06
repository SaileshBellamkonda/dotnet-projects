// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The volatile-line rules and the secret-line rules that were added to a service collection with <see cref="ConfigBuilderExtensions"/>, in the order they were added, and whether the built-in volatile-line rules are in force.
/// </summary>
/// <remarks>
/// <para>
/// One registry lives in a service collection, found by looking for its instance among the descriptors (the collection is the only state a builder has), and it is also registered as a singleton so that the container can
/// read it when it creates the normalizer and the client. It does not use <c>TryAddEnumerable</c> with an instance, because that de-duplicates by the runtime type: a verb of a package that is called once for each
/// credential domain creates its rules again, so the registry compares them by value instead. The rules are shared by every credential domain.
/// </para>
/// <para>
/// A volatile-line rule is identified by its pattern (compared exactly) and its device type (compared ignoring case; the caller has already trimmed it of white space), a secret-line rule by its pattern and, when it was made with a compiled
/// expression, by the options of that expression: a rule made from a pattern and a rule made from an expression are two rules. The evidence is for people and takes no part in it: the first rule that was added is the one that is kept. The
/// registry only stores rules that the caller has checked.
/// </para>
/// <para>
/// The built-in volatile-line patterns are a group, not rules of the registry: the registry only remembers whether the group is in force (it is until
/// <see cref="ConfigBuilderExtensions.RemoveBuiltInVolatileLineRules"/> takes it out), and the normalizer it makes applies the built-in patterns while it is. The feature log is where the group is recorded.
/// </para>
/// <para>
/// The built-in redaction rules are no part of the registry: they are always in force. What the registry adds to them is the secret-line rules and the stateful rules, which <see cref="CreateRedaction"/> gives to every client of the container.
/// </para>
/// <para>
/// The registry also keeps what a package contributes to the configuration data of its own platforms: the switches that send a device type name, or every device type name that starts with a prefix, to a config family
/// (<see cref="ConfigBuilderExtensions.AddConfigFamilyName"/>, <see cref="ConfigBuilderExtensions.AddConfigFamilyPrefix"/>), the volatile-line rules of one config family (<see cref="ConfigBuilderExtensions.AddFamilyVolatileLineRule"/>) and the stateful secret-line rules
/// (<see cref="ConfigBuilderExtensions.AddStatefulSecretLineRule"/>). They are identified by value like the other rules (a switch by its name or prefix, a family rule by its family and pattern, a stateful rule by its name), and the first one that was added is the one
/// that is kept. The normalizer and the redactions that the container makes read them from here, so they reach only the container whose service collection they were added to.
/// </para>
/// </remarks>
internal sealed class ConfigRuleRegistry
{
	private readonly Lock _gate = new();

	private readonly List<VolatileLineRule> _volatile = [];

	private readonly List<SecretLineRule> _secret = [];

	private readonly List<FamilySwitch> _switches = [];

	private readonly List<FamilyVolatileLineRule> _familyVolatile = [];

	private readonly List<StatefulSecretLineRule> _stateful = [];

	private bool _builtInVolatileRules = true;

	/// <summary>Finds the registry of a service collection, or creates and registers it.</summary>
	/// <param name="services">The service collection.</param>
	/// <returns>The registry of <paramref name="services"/>.</returns>
	internal static ConfigRuleRegistry For(IServiceCollection services)
	{
		ArgumentNullException.ThrowIfNull(services);

		foreach (ServiceDescriptor descriptor in services)
		{
			if (descriptor.ServiceType == typeof(ConfigRuleRegistry) && descriptor.ImplementationInstance is ConfigRuleRegistry existing)
			{
				return existing;
			}
		}

		ConfigRuleRegistry registry = new();
		services.AddSingleton(registry);
		return registry;
	}

	/// <summary>Gets the volatile-line rules that were added, in the order they were added.</summary>
	/// <value>A snapshot; each rule has its device type trimmed of white space.</value>
	internal IReadOnlyList<VolatileLineRule> VolatileRules
	{
		get
		{
			lock (_gate)
			{
				return [.. _volatile];
			}
		}
	}

	/// <summary>Gets the secret-line rules that were added, in the order they were added.</summary>
	/// <value>A snapshot.</value>
	internal IReadOnlyList<SecretLineRule> SecretRules
	{
		get
		{
			lock (_gate)
			{
				return [.. _secret];
			}
		}
	}

	/// <summary>Gets the device type names that were switched to a config family, in the order they were switched.</summary>
	/// <value>A snapshot with the names compared ignoring case.</value>
	internal IReadOnlyDictionary<string, ConfigFamilyId> FamilyNames
	{
		get
		{
			lock (_gate)
			{
				return _switches.Where(static entry => !entry.IsPrefix).ToDictionary(static entry => entry.Value, static entry => entry.Family, StringComparer.OrdinalIgnoreCase);
			}
		}
	}

	/// <summary>Gets the prefixes that were switched to a config family, in the order they were switched.</summary>
	/// <value>A snapshot; the first prefix that a device type name starts with decides its family.</value>
	internal IReadOnlyList<KeyValuePair<string, ConfigFamilyId>> FamilyPrefixes
	{
		get
		{
			lock (_gate)
			{
				return [.. _switches.Where(static entry => entry.IsPrefix).Select(static entry => KeyValuePair.Create(entry.Value, entry.Family))];
			}
		}
	}

	/// <summary>Gets the stateful secret-line rules that were added, in the order they were added.</summary>
	/// <value>A snapshot.</value>
	internal IReadOnlyList<StatefulSecretLineRule> StatefulRules
	{
		get
		{
			lock (_gate)
			{
				return [.. _stateful];
			}
		}
	}

	/// <summary>Records whether the built-in volatile-line rules are in force, which the normalizer that is made afterwards follows.</summary>
	/// <param name="inForce"><see langword="true"/> to apply the built-in patterns, <see langword="false"/> to leave them out.</param>
	internal void SetBuiltInVolatileRules(bool inForce)
	{
		lock (_gate)
		{
			_builtInVolatileRules = inForce;
		}
	}

	/// <summary>Records a volatile-line rule; a rule with the same pattern and device type that was added before makes this call change nothing.</summary>
	/// <param name="rule">The checked rule, with its device type already trimmed of white space.</param>
	internal void AddVolatile(VolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		lock (_gate)
		{
			if (!_volatile.Exists(existing => string.Equals(existing.Pattern, rule.Pattern, StringComparison.Ordinal) && string.Equals(existing.DeviceType, rule.DeviceType, StringComparison.OrdinalIgnoreCase)))
			{
				_volatile.Add(rule);
			}
		}
	}

	/// <summary>Records a secret-line rule; a rule that is the same (<see cref="IsSameSecretRule"/>) as one that was added before makes this call change nothing.</summary>
	/// <param name="rule">The checked rule.</param>
	internal void AddSecret(SecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		lock (_gate)
		{
			if (!_secret.Exists(existing => IsSameSecretRule(existing, rule)))
			{
				_secret.Add(rule);
			}
		}
	}

	// Two secret-line rules are the same when their patterns are equal and both were made from a pattern, or both from an expression with the same options. The key of the feature log (ConfigBuilderExtensions.SecretRuleKey) tells them apart the same way.
	private static bool IsSameSecretRule(SecretLineRule first, SecretLineRule second) =>
		string.Equals(first.Pattern, second.Pattern, StringComparison.Ordinal) && first.Expression?.Options == second.Expression?.Options;

	/// <summary>Finds the config family that a device type name, or a prefix, was switched to.</summary>
	/// <param name="value">The name or the prefix, trimmed of white space.</param>
	/// <param name="isPrefix"><see langword="true"/> to look among the prefixes, <see langword="false"/> among the names.</param>
	/// <param name="family">The family it was switched to.</param>
	/// <returns><see langword="true"/> when the name or the prefix was switched; the comparison ignores case.</returns>
	internal bool TryGetFamilySwitch(string value, bool isPrefix, out ConfigFamilyId family)
	{
		ArgumentNullException.ThrowIfNull(value);

		lock (_gate)
		{
			FamilySwitch found = _switches.Find(entry => entry.IsPrefix == isPrefix && string.Equals(entry.Value, value, StringComparison.OrdinalIgnoreCase));
			family = found.Family;
			return found.Value is not null;
		}
	}

	/// <summary>Records the switch of a device type name, or of a prefix, to a config family; one that was added before with the same name or prefix makes this call change nothing.</summary>
	/// <param name="value">The name or the prefix, trimmed of white space.</param>
	/// <param name="isPrefix"><see langword="true"/> for a prefix, <see langword="false"/> for a name.</param>
	/// <param name="family">The family.</param>
	internal void AddFamilySwitch(string value, bool isPrefix, ConfigFamilyId family)
	{
		ArgumentNullException.ThrowIfNull(value);

		lock (_gate)
		{
			if (!_switches.Exists(entry => entry.IsPrefix == isPrefix && string.Equals(entry.Value, value, StringComparison.OrdinalIgnoreCase)))
			{
				_switches.Add(new FamilySwitch(value, isPrefix, family));
			}
		}
	}

	/// <summary>Records a volatile-line rule of a config family; a rule with the same family and pattern that was added before makes this call change nothing.</summary>
	/// <param name="rule">The checked rule.</param>
	internal void AddFamilyVolatile(FamilyVolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		lock (_gate)
		{
			if (!_familyVolatile.Exists(existing => existing.Family == rule.Family && string.Equals(existing.Pattern, rule.Pattern, StringComparison.Ordinal)))
			{
				_familyVolatile.Add(rule);
			}
		}
	}

	/// <summary>Takes a volatile-line rule of a config family out; the rule is found by its key, the key under which its addition was recorded in the feature log, and never by matching a pattern against the rules.</summary>
	/// <param name="rule">The rule.</param>
	/// <returns><see langword="true"/> when the rule was removed; <see langword="false"/> when none had its key.</returns>
	internal bool RemoveFamilyVolatile(FamilyVolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		string key = ConfigBuilderExtensions.FamilyVolatileRuleKey(rule);
		lock (_gate)
		{
			return _familyVolatile.RemoveAll(existing => string.Equals(ConfigBuilderExtensions.FamilyVolatileRuleKey(existing), key, StringComparison.Ordinal)) > 0;
		}
	}

	/// <summary>Records a stateful secret-line rule; a rule with the same name that was added before makes this call change nothing.</summary>
	/// <param name="rule">The checked rule.</param>
	internal void AddStateful(StatefulSecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		lock (_gate)
		{
			if (!_stateful.Exists(existing => string.Equals(existing.Name, rule.Name, StringComparison.OrdinalIgnoreCase)))
			{
				_stateful.Add(rule);
			}
		}
	}

	/// <summary>Takes a volatile-line rule out; the rule is found by its pattern (compared exactly) and its device type (compared ignoring case).</summary>
	/// <param name="rule">The rule, with its device type already trimmed of white space.</param>
	/// <returns><see langword="true"/> when a rule was removed; <see langword="false"/> when none matched.</returns>
	internal bool RemoveVolatile(VolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		lock (_gate)
		{
			return _volatile.RemoveAll(existing => string.Equals(existing.Pattern, rule.Pattern, StringComparison.Ordinal) && string.Equals(existing.DeviceType, rule.DeviceType, StringComparison.OrdinalIgnoreCase)) > 0;
		}
	}

	/// <summary>Takes a secret-line rule out; the rule is found as <see cref="AddSecret"/> finds it.</summary>
	/// <param name="rule">The rule.</param>
	/// <returns><see langword="true"/> when a rule was removed; <see langword="false"/> when none matched.</returns>
	internal bool RemoveSecret(SecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		lock (_gate)
		{
			return _secret.RemoveAll(existing => IsSameSecretRule(existing, rule)) > 0;
		}
	}

	/// <summary>Takes a stateful secret-line rule out; the rule is found by its name, compared ignoring case.</summary>
	/// <param name="rule">The rule.</param>
	/// <returns><see langword="true"/> when a rule was removed; <see langword="false"/> when none had its name.</returns>
	internal bool RemoveStateful(StatefulSecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		lock (_gate)
		{
			return _stateful.RemoveAll(existing => string.Equals(existing.Name, rule.Name, StringComparison.OrdinalIgnoreCase)) > 0;
		}
	}

	/// <summary>Makes the redaction that every client of the container starts from: the stateful rules and the secret-line rules as they are now.</summary>
	/// <returns>The redaction; an expression that a rule was made with is used as it is, and a pattern is compiled with the rules of <see cref="NetTillerOptions.SecretLinePatterns"/>.</returns>
	internal ConfigRedaction CreateRedaction()
	{
		SecretLineRule[] secrets;
		StatefulSecretLineRule[] stateful;
		lock (_gate)
		{
			secrets = [.. _secret];
			stateful = [.. _stateful];
		}

		return new ConfigRedaction(stateful, [.. secrets.Select(static rule => rule.Expression ?? ConfigRedactor.CompileExtras([rule.Pattern])[0])]);
	}

	/// <summary>Makes the table that resolves the config family of a device type for a container: the platforms of its driver registry, and the switches that were added to its service collection.</summary>
	/// <param name="drivers">The driver registry of the container.</param>
	/// <returns>The table over <paramref name="drivers"/> and the switches of the registry.</returns>
	internal ConfigFamilyTable CreateFamilyTable(DeviceDriverRegistry drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return ConfigFamilyTable.For(drivers, FamilyNames, FamilyPrefixes);
	}

	/// <summary>Makes the normalizer that the container hands to the client, for a container.</summary>
	/// <param name="provider">The service provider of the container; its driver registry is where a device type gets its config family.</param>
	/// <returns>A normalizer over the built-in patterns (while the group is in force) and the volatile-line rules that were added to the service collection of <paramref name="provider"/>, if any (<see cref="CreateNormalizer"/>).</returns>
	internal static ConfigNormalizer CreateNormalizerFor(IServiceProvider provider)
	{
		ArgumentNullException.ThrowIfNull(provider);

		DeviceDriverRegistry drivers = provider.GetRequiredService<DeviceDriverRegistry>();
		ConfigRuleRegistry? registry = provider.GetService<ConfigRuleRegistry>();
		ConfigFamilyTable families = registry is null ? ConfigFamilyTable.For(drivers) : registry.CreateFamilyTable(drivers);
		return registry?.CreateNormalizer(families) ?? new ConfigNormalizer(options: null, families);
	}

	/// <summary>Makes the normalizer that the client hashes through.</summary>
	/// <param name="families">The table that resolves the config family of a device type: the one over the driver registry of the container.</param>
	/// <returns>
	/// A normalizer over the built-in patterns (while the group is in force), the volatile-line rules, the volatile-line
	/// rules of a family and the switches that were added, which takes the config family of a device type from
	/// <paramref name="families"/>. It is not what a normalizer made with the public constructor makes in general:
	/// a platform that the host registered or took out of the driver registry, a switch and a rule of a family change what it makes of a configuration. Only when the registry holds the built-in platforms and nothing was added is the hash of every configuration the one that the public constructor makes.
	/// </returns>
	internal ConfigNormalizer CreateNormalizer(ConfigFamilyTable families)
	{
		ArgumentNullException.ThrowIfNull(families);

		VolatileLineRule[] rules;
		FamilyVolatileLineRule[] familyRules;
		bool builtIn;
		lock (_gate)
		{
			rules = [.. _volatile];
			builtIn = _builtInVolatileRules;
			familyRules = [.. _familyVolatile];
		}

		ConfigNormalizerOptions options = new() { UseBuiltInPatterns = builtIn };
		foreach (VolatileLineRule rule in rules)
		{
			if (rule.DeviceType is null)
			{
				options.AdditionalPatterns.Add(rule.Pattern);
				continue;
			}

			if (!options.AdditionalPatternsByDeviceType.TryGetValue(rule.DeviceType, out IList<string>? patterns))
			{
				patterns = new List<string>();
				options.AdditionalPatternsByDeviceType[rule.DeviceType] = patterns;
			}

			patterns.Add(rule.Pattern);
		}

		return new ConfigNormalizer(options, families, familyRules);
	}

	/// <summary>The switch of a device type name, or of a name prefix, to a config family.</summary>
	/// <param name="Value">The name or the prefix, trimmed of white space.</param>
	/// <param name="IsPrefix"><see langword="true"/> when <paramref name="Value"/> is a prefix of names.</param>
	/// <param name="Family">The family the name or the names with the prefix are switched to.</param>
	internal readonly record struct FamilySwitch(string Value, bool IsPrefix, ConfigFamilyId Family);
}
