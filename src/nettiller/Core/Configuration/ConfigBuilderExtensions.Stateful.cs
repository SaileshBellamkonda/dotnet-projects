// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <content>
/// The verbs with which a package contributes, and takes back, a stateful secret-line rule.
/// </content>
public static partial class ConfigBuilderExtensions
{
	/// <summary>The message of a stateful secret-line rule whose name is not a name of the feature grammar; the name is not repeated.</summary>
	internal const string INVALID_RULE_NAME_MESSAGE = "A stateful secret-line rule needs a name of 1 to 64 letters, digits, dots, hyphens or underscores.";

	/// <summary>Adds a stateful secret-line rule: a rule that masks the secrets of lines that only the lines before them make recognizable.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/>, <paramref name="rule"/> or the delegate of <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="rule"/> is not one to 64 letters, digits, dots, hyphens or underscores; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// <b>Effect on the snapshot.</b> The redaction of a client makes one state for each rule at the start of every call (<see cref="StatefulSecretLineRule.Begin"/>), shows it each line it scans (<see cref="IStatefulSecretLineScan.Observe"/>) and lets it mask the line on each pass
	/// (<see cref="IStatefulSecretLineScan.Redact"/>), after the built-in rules and before the secret-line rules of the host and of the container, so it is given the line as the built-in rules left it. A rule can only mask: a result that is not the line with spans replaced by
	/// <see cref="ConfigRedactor.MASK"/> masks the whole line (see <see cref="IStatefulSecretLineScan.Redact"/>), and a line of more than 4096 characters that the rule would change is masked whole. It masks the text of the snapshot only when the domain redacts at all
	/// (<see cref="NetTillerOptions.RedactConfigSecrets"/>), and <b>never changes the hash</b>, which covers the unredacted text. The state belongs to one call: what a rule remembers while it reads one text never reaches another text.
	/// </para>
	/// <para>
	/// The rules are shared by every credential domain and device type of the container and identified by name, whatever
	/// their delegates: the first rule of a name is the one that is kept, so a verb of a package that is called once for
	/// each credential domain adds its rule once. A client reads the rules when it is made, so a call made
	/// after that changes nothing for it; text that belongs to no container (<see cref="ConfigRedactor.Redact(string, IEnumerable{string})"/> and <c>SecretMasker</c>) is not masked by these rules.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder AddStatefulSecretLineRule(this IConfigRulesBuilder builder, StatefulSecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);
		ArgumentNullException.ThrowIfNull(rule.Begin, nameof(rule));

		if (!FeatureNames.IsValidName(rule.Name))
		{
			throw new ArgumentException(INVALID_RULE_NAME_MESSAGE, nameof(rule));
		}

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, StatefulRuleKey(rule), FeatureScope.Container))
		{
			ConfigRuleRegistry.For(builder.Services).AddStateful(rule);
		}

		return builder;
	}

	/// <summary>Removes a stateful secret-line rule that was added with <see cref="AddStatefulSecretLineRule"/>.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule to remove; it is found by its name, compared ignoring case, whatever its delegate.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="rule"/> is not one to 64 letters, digits, dots, hyphens or underscores; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// The built-in rules, which no verb removes, and the other rules are not touched. Removing a rule that is not there is
	/// information, not a problem. A line that the rule masked is no longer masked by it, so a text that is redacted
	/// afterwards may hold a secret that the rule hid before: remove a stateful rule only when the lines it matched
	/// are covered another way. A client reads the rules when it is made, so a removal made afterwards changes nothing for it.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder RemoveStatefulSecretLineRule(this IConfigRulesBuilder builder, StatefulSecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);

		if (!FeatureNames.IsValidName(rule.Name))
		{
			throw new ArgumentException(INVALID_RULE_NAME_MESSAGE, nameof(rule));
		}

		_ = ConfigRuleRegistry.For(builder.Services).RemoveStateful(rule);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, StatefulRuleKey(rule), FeatureScope.Container);
		return builder;
	}

	/// <summary>Gets the key under which a stateful secret-line rule is recorded in the feature log.</summary>
	/// <param name="rule">The rule, with a valid name.</param>
	/// <returns><c>stateful-secret-line.</c> and a fingerprint of the name, which does not hold it.</returns>
	internal static string StatefulRuleKey(StatefulSecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		return "stateful-secret-line." + Fingerprint(rule.Name.ToUpperInvariant());
	}
}
