// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Extension methods on the configuration-rules scope that let a package (or the host) teach the configuration snapshot of the client about lines of a platform that the built-in rules do not know: lines the hash must leave out, and lines that carry a secret.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IConfigRulesBuilder"/>, the scope that <see cref="FeatureScopeExtensions.ConfigureConfigRules"/> opens. The rules are <b>shared by every credential domain</b>: they are kept
/// with the service collection, not with the domain of the builder they were added through, because the hash of a configuration has to be a function of the device type and the text, not of the domain that asked. A rule added
/// through a keyed builder therefore reaches the client of every domain. Domain-specific secret patterns belong in <see cref="NetTillerOptions.SecretLinePatterns"/>.
/// </para>
/// <para>
/// The rules are additive: they come on top of the built-in patterns and rules, and the verbs that take a rule never remove or replace a built-in one; a <c>Remove</c> verb takes out a rule that an <c>Add</c> verb added. A rule is identified by its value, so a verb of a package
/// that is called once for each credential domain, and creates new rule objects each time, adds each rule once. The container hands the client a <see cref="ConfigNormalizer"/> over the
/// volatile-line rules that were added (and the built-in patterns, while the group of the built-in volatile-line rules is in force), which takes the config family of a device type from the driver registry of the container. A normalizer that the host
/// registered itself wins, and so does one that it makes by hand: it drops what the container contributes to the hash, which is the switches of a name and of a prefix (<see cref="AddConfigFamilyName"/>, <see cref="AddConfigFamilyPrefix"/>) and the volatile-line rules (also those of a config family,
/// <see cref="AddFamilyVolatileLineRule"/>), because only the normalizer of the container is made over them. It drops
/// nothing of the redaction: the secret-line rules and the stateful scans (<see cref="AddStatefulSecretLineRule"/>) go
/// from the container to the client directly, and the client reads them once, when it is made.
/// </para>
/// <para>
/// <b>The built-in rules are two default groups</b>, which the first <c>AddNetTiller</c> of a service collection puts in force: the built-in volatile-line rules (<see cref="AddBuiltInVolatileLineRules"/>, <see cref="RemoveBuiltInVolatileLineRules"/>) and the
/// built-in redaction rules, which are always in force and which no verb removes (the catalog lists them under the key <c>built-in.redaction</c>). A group is one item of the catalog, not a rule of the host, so the verbs that take a rule never touch it.
/// <see cref="NetTillerBuilderExtensions.RemoveDefaults"/> removes the volatile-line group and leaves the redaction group alone.
/// </para>
/// <para>
/// A rule is checked when it is added, and a rule that is refused is not kept: the call throws an <see cref="ArgumentException"/> whose message is fixed text that never repeats the pattern (a pattern can be derived from
/// a device and the parser's own message quotes it), and no inner exception is chained for the same reason. A missing rule is an <see cref="ArgumentNullException"/>. A pattern is refused when it is null, empty or white
/// space, when it has more than 1024 characters, and when it is not a regular expression.
/// </para>
/// <para>
/// <b>Scope: the whole container.</b> Every verb of this class records itself in the feature log (<see cref="FeatureCatalog"/>) on the configuration-rule seam with the container scope, under the owner of NetTiller.Core. The key
/// of a rule holds its kind and a fingerprint of its value (<c>volatile-line.1a2b3c4d5e6f7a8b</c>), never the pattern,
/// so the log carries nothing the host wrote; the key of a built-in group is fixed text (<c>built-in.volatile-line</c>,
/// <c>built-in.redaction</c>). A call from the builder of a credential domain is information that it
/// applies to every domain. Removing a rule that is not there is information, not a problem.
/// </para>
/// </remarks>
public static partial class ConfigBuilderExtensions
{
	/// <summary>The longest pattern, in characters, that a rule may have.</summary>
	internal const int MAX_PATTERN_LENGTH = 1024;

	/// <summary>The message of a rule whose pattern is null, empty or white space.</summary>
	internal const string BLANK_PATTERN_MESSAGE = "A configuration rule needs a pattern, and the pattern is null, empty or white space.";

	/// <summary>The message of a rule whose pattern is longer than <see cref="MAX_PATTERN_LENGTH"/>; the pattern is not repeated.</summary>
	internal const string PATTERN_TOO_LONG_MESSAGE = "A configuration rule has a pattern of more than 1024 characters.";

	/// <summary>The message of a rule whose pattern is not a regular expression; the pattern is not repeated.</summary>
	internal const string INVALID_PATTERN_MESSAGE = "A configuration rule has a pattern that is not a valid regular expression.";

	/// <summary>The message of a volatile-line rule whose pattern the linear-time engine cannot run; the pattern is not repeated.</summary>
	internal const string NOT_LINEAR_TIME_MESSAGE = "A volatile-line rule has a pattern that the linear-time regular expression engine cannot run. A lookaround, a back reference, an atomic group or a conditional is not allowed.";

	/// <summary>The message of a volatile-line rule whose device type is empty or white space; the value is not repeated.</summary>
	internal const string INVALID_DEVICE_TYPE_MESSAGE = "A volatile-line rule has a device type that is empty or white space. Use null for a rule that applies to every device type.";

	/// <summary>The message of a secret-line rule whose compiled expression has no match timeout; nothing of the expression is repeated.</summary>
	internal const string NO_MATCH_TIMEOUT_MESSAGE = "A secret-line rule with a compiled expression needs a match timeout.";

	/// <summary>The message of a secret-line rule whose compiled expression runs on the linear-time engine; nothing of the expression is repeated.</summary>
	internal const string NON_BACKTRACKING_MESSAGE = "A secret-line rule cannot use an expression of the linear-time engine (RegexOptions.NonBacktracking), which reports only the last capture of a group that repeats.";

	/// <summary>The message of a secret-line rule whose compiled expression matches from the right; nothing of the expression is repeated.</summary>
	internal const string RIGHT_TO_LEFT_MESSAGE = "A secret-line rule cannot use an expression that matches from the right (RegexOptions.RightToLeft).";

	/// <summary>The key under which the group of the built-in volatile-line rules is recorded in the feature log.</summary>
	internal const string BUILT_IN_VOLATILE_KEY = "built-in.volatile-line";

	/// <summary>The key under which the group of the built-in redaction rules is recorded in the feature log.</summary>
	internal const string BUILT_IN_REDACTION_KEY = "built-in.redaction";

	// Only whether the linear-time engine accepts the pattern matters here: the expression is thrown away, so the value of the timeout is of no consequence.
	private static readonly TimeSpan _probeTimeout = TimeSpan.FromMilliseconds(500);

	/// <summary>Adds a volatile-line rule: a line that the configuration hash leaves out for a device type, or for every device type.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The pattern of <paramref name="rule"/> is null, empty, white space, longer than 1024 characters, not a regular expression, or not runnable on the linear-time engine, or its device type is empty or white space; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// <b>Effect on the hash.</b> A line that matches the pattern is dropped by the <see cref="ConfigNormalizer"/> that the client hashes through, so two reads of an unchanged configuration that differ in that line hash
	/// the same. The text of the snapshot is not normalized and still holds the line. The rule changes the hash of its device type only (every device type when <see cref="VolatileLineRule.DeviceType"/> is
	/// <see langword="null"/>), so a hash stored before the rule was added changes once, for that device type, the first time it is read again. A platform that a package adds keeps the built-in patterns of every platform family; the rule
	/// comes on top.
	/// </para>
	/// <para>
	/// <b>Strict on purpose.</b> The pattern must be one that the linear-time regular expression engine (<see cref="RegexOptions.NonBacktracking"/>) can run, so a lookaround, a back reference, an atomic group or a conditional
	/// is refused. A pattern that needs the backtracking engine can exceed its match timeout on a crafted line, and a timeout inside the hash would make the hash differ from one read to the next. The patterns of
	/// <see cref="ConfigNormalizerOptions"/> keep their fallback to the backtracking engine; this method does not.
	/// </para>
	/// <para>
	/// The device type is trimmed of white space, as the keys of <see cref="ConfigNormalizerOptions.AdditionalPatternsByDeviceType"/> are, and compared
	/// ignoring case. It is a base device type or an alias (<c>cisco_ios</c>), the same for every session protocol. The rules are shared by every credential domain and added once by value (the pattern and the device type, whatever the evidence); see <see cref="ConfigBuilderExtensions"/>.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder AddVolatileLineRule(this IConfigRulesBuilder builder, VolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);

		CheckPattern(rule.Pattern, nameof(rule));
		string? deviceType = rule.DeviceType is null ? null : TrimDeviceType(rule.DeviceType, nameof(rule));
		CheckRunsInLinearTime(rule.Pattern, nameof(rule));

		VolatileLineRule normalized = rule with { DeviceType = deviceType };
		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, VolatileRuleKey(normalized), FeatureScope.Container))
		{
			ConfigRuleRegistry.For(builder.Services).AddVolatile(normalized);
		}

		return builder;
	}

	/// <summary>Removes a volatile-line rule that was added with <see cref="AddVolatileLineRule"/>.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule to remove; it is found by its pattern and its device type, whatever its evidence says.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The pattern of <paramref name="rule"/> is null, empty, white space or longer than 1024 characters, or its device type is empty or white space; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// The rule is found as <see cref="AddVolatileLineRule"/> finds it: by its pattern and its device type (trimmed of white space, compared ignoring case). The built-in patterns are not touched by this verb (<see cref="RemoveBuiltInVolatileLineRules"/> removes them). Removing a
	/// rule that is not there is information, not a problem. The hash of the device type changes back to what it was before the rule, once, the first time it is read again.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder RemoveVolatileLineRule(this IConfigRulesBuilder builder, VolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);

		CheckPattern(rule.Pattern, nameof(rule));
		string? deviceType = rule.DeviceType is null ? null : TrimDeviceType(rule.DeviceType, nameof(rule));

		VolatileLineRule normalized = rule with { DeviceType = deviceType };
		_ = ConfigRuleRegistry.For(builder.Services).RemoveVolatile(normalized);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, VolatileRuleKey(normalized), FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds a secret-line rule: a line whose secret the redaction of a device text masks.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The pattern of <paramref name="rule"/> is null, empty, white space, longer than
	/// 1024 characters or not a regular expression, or its compiled expression has no match timeout, runs on the
	/// linear-time engine or matches from the right; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// <b>Effect on the snapshot.</b> The rule is applied by the redaction of the client after the built-in rules and the stateful rules, on the line as those left it, and after <see cref="NetTillerOptions.SecretLinePatterns"/> of the domain, with the semantics
	/// of those patterns: a named group <c>secret</c> is the part that is masked, otherwise the whole line is. A line of more than 4096 characters that the rule would change, or on which it times out, is masked whole. It masks the text of the snapshot only when the domain redacts at all
	/// (<see cref="NetTillerOptions.RedactConfigSecrets"/>), and <b>never changes the hash</b>, which covers the unredacted text. It applies to every device type and every credential domain of the container; text that belongs to no container
	/// (<see cref="ConfigRedactor.Redact(string, IEnumerable{string})"/> and <c>SecretMasker</c>) is not masked by it. The client reads the rules when it is made, so a rule added afterwards changes nothing for it.
	/// </para>
	/// <para>
	/// <b>Never skipped.</b> A pattern follows the compile rules of the redactor: a pattern that is not a regular expression is refused here, because skipping it later would silently leak what it was meant to hide. A
	/// pattern that only the backtracking engine can run is accepted, as it is for <see cref="NetTillerOptions.SecretLinePatterns"/>; the redactor gives it a match timeout and masks a line on which it times out. A compiled expression is
	/// used as it is, so it must carry its own match timeout. One that runs on the linear-time engine (<see cref="RegexOptions.NonBacktracking"/>) is refused, because that engine reports only the last capture of a group that repeats, and so is one that matches from the right.
	/// </para>
	/// <para>
	/// The rules are shared by every credential domain and added once by value, whatever the evidence (see <see cref="SecretLineRule"/> and <see cref="ConfigBuilderExtensions"/>).
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder AddSecretLineRule(this IConfigRulesBuilder builder, SecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);

		CheckPattern(rule.Pattern, nameof(rule));
		if (rule.Expression is { } expression)
		{
			CheckBoundedAndLeftToRight(expression, nameof(rule));
		}
		else
		{
			CheckCompilesAsSecretPattern(rule.Pattern, nameof(rule));
		}

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, SecretRuleKey(rule), FeatureScope.Container))
		{
			ConfigRuleRegistry.For(builder.Services).AddSecret(rule);
		}

		return builder;
	}

	/// <summary>Removes a secret-line rule that was added with <see cref="AddSecretLineRule"/>.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule to remove; it is found as <see cref="AddSecretLineRule"/> finds it, whatever its evidence says.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The pattern of <paramref name="rule"/> is null, empty, white space or longer than 1024 characters; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// The rule is found as <see cref="AddSecretLineRule"/> finds it: by its pattern, and for a rule made from an
	/// expression also by the options of the expression (see <see cref="SecretLineRule"/>). The built-in redaction rules,
	/// which no verb removes, and <see cref="NetTillerOptions.SecretLinePatterns"/> are not touched by this verb. Removing a
	/// rule that is not there is
	/// information, not a problem. A line that the rule masked is no longer masked by it, so a snapshot that is taken afterwards may hold a secret that the rule hid before: remove a secret-line rule only when the line it
	/// matched is covered another way.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder RemoveSecretLineRule(this IConfigRulesBuilder builder, SecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);

		CheckPattern(rule.Pattern, nameof(rule));

		_ = ConfigRuleRegistry.For(builder.Services).RemoveSecret(rule);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, SecretRuleKey(rule), FeatureScope.Container);
		return builder;
	}

	/// <summary>Adds the built-in volatile-line rules: the patterns of the lines that the configuration hash leaves out, which NetTiller.Core knows for the platforms it supports.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The first <c>AddNetTiller</c> of a service collection calls this verb for the whole container, so a container has the built-in patterns without asking: the hash of every configuration is what it always was. The verb is for the host that
	/// removed the group (with <see cref="RemoveBuiltInVolatileLineRules"/> or <see cref="NetTillerBuilderExtensions.RemoveDefaults"/>) and wants it back; it changes nothing while the group is in force. The hash of a device type changes once, the first time a
	/// configuration is read again.
	/// </para>
	/// <para>
	/// The group is recorded in the feature log on the configuration-rule seam with the container scope, under the owner of NetTiller.Core, with the key <c>built-in.volatile-line</c>. The volatile-line rules that a host added with
	/// <see cref="AddVolatileLineRule"/> are not part of the group, and a normalizer made by hand has none: only the normalizer that the container hands to the client does. The normalizer is
	/// created when it is first resolved, so a call made after that is not seen by it.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder AddBuiltInVolatileLineRules(this IConfigRulesBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, BUILT_IN_VOLATILE_KEY, FeatureScope.Container))
		{
			ConfigRuleRegistry.For(builder.Services).SetBuiltInVolatileRules(true);
		}

		return builder;
	}

	/// <summary>Removes the built-in volatile-line rules, so that the configuration hash leaves out only the lines of the volatile-line rules that the host added.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <b>This changes every snapshot hash.</b> The built-in patterns drop the lines that a platform rewrites on every read (a clock stamp, a byte count, a change marker). Without them such a line is part of the hash, so two reads of an unchanged
	/// configuration can hash differently, and every hash stored before the removal differs from the one that is made after it. Remove the group when the host normalizes the text itself, or compares hashes of its own.
	/// </para>
	/// <para>
	/// The group is in force again with <see cref="AddBuiltInVolatileLineRules"/>. <see cref="NetTillerBuilderExtensions.RemoveDefaults"/> removes it as well, and a second <c>AddNetTiller</c> never brings it back. Removing the group when it is not in force is information, not a
	/// problem. The rules belong to the whole container, so the call applies to every credential domain, and one made from the builder of a keyed domain says so in the feature log. The rules that the host added with <see cref="AddVolatileLineRule"/> stay, and
	/// a normalizer made by hand keeps its patterns, because it knows no container. The normalizer is created when it is first resolved, so a call made after that is not seen by it.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder RemoveBuiltInVolatileLineRules(this IConfigRulesBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		if (FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, BUILT_IN_VOLATILE_KEY, FeatureScope.Container))
		{
			ConfigRuleRegistry.For(builder.Services).SetBuiltInVolatileRules(false);
		}

		return builder;
	}

	/// <summary>Records the built-in redaction rules in the feature log, which <see cref="ConfigDefaultGroups.BuiltInRedactionRules"/> does for the first <c>AddNetTiller</c> of a service collection.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The built-in redaction rules are always in force: no verb takes them out, and the record only lists them in the catalog on the configuration-rule seam with the container scope, under the owner of NetTiller.Core, with the key <c>built-in.redaction</c>.
	/// </para>
	/// </remarks>
	internal static IConfigRulesBuilder AddBuiltInRedactionRules(this IConfigRulesBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		_ = FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, BUILT_IN_REDACTION_KEY, FeatureScope.Container);
		return builder;
	}

	/// <summary>Gets the key under which a volatile-line rule is recorded in the feature log.</summary>
	/// <param name="rule">The rule, with its device type already trimmed of white space.</param>
	/// <returns><c>volatile-line.</c> and a fingerprint of the pattern and the device type, which holds neither.</returns>
	internal static string VolatileRuleKey(VolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		return "volatile-line." + Fingerprint($"{rule.DeviceType?.ToUpperInvariant()}\n{rule.Pattern}");
	}

	/// <summary>Gets the key under which a secret-line rule is recorded in the feature log.</summary>
	/// <param name="rule">The rule.</param>
	/// <returns><c>secret-line.</c> and a fingerprint of the pattern, which does not hold it; for a rule made from an expression, <c>secret-line.regex-</c> and a fingerprint of the options and the pattern, so that it is never the key of a pattern.</returns>
	internal static string SecretRuleKey(SecretLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		return rule.Expression is { } expression
			? "secret-line.regex-" + Fingerprint(string.Create(CultureInfo.InvariantCulture, $"{(int)expression.Options}\n{rule.Pattern}"))
			: "secret-line." + Fingerprint(rule.Pattern);
	}

	// The first 16 hexadecimal digits of SHA-256: stable across runs, which a key that appears in a log must be, and long enough that two rules do not share a key.
	private static string Fingerprint(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16];

	private static void CheckPattern(string? pattern, string paramName)
	{
		if (string.IsNullOrWhiteSpace(pattern))
		{
			throw new ArgumentException(BLANK_PATTERN_MESSAGE, paramName);
		}

		if (pattern.Length > MAX_PATTERN_LENGTH)
		{
			throw new ArgumentException(PATTERN_TOO_LONG_MESSAGE, paramName);
		}
	}

	private static string TrimDeviceType(string deviceType, string paramName)
	{
		string trimmed = deviceType.Trim();
		return string.IsNullOrWhiteSpace(trimmed) ? throw new ArgumentException(INVALID_DEVICE_TYPE_MESSAGE, paramName) : trimmed;
	}

	// The expression is built the way ConfigNormalizer builds an additional pattern (linear-time engine first, the backtracking engine only for a construct the first lacks), so a pattern that passes here
	// is a pattern the normalizer runs on the linear-time engine.
	private static void CheckRunsInLinearTime(string pattern, string paramName)
	{
		Regex expression;
		try
		{
			expression = Engine.PatternCache.Build(pattern, RegexOptions.CultureInvariant, _probeTimeout);
		}
		catch (ArgumentException)
		{
			// The parser's exception quotes the pattern, so it is neither chained nor repeated.
			throw new ArgumentException(INVALID_PATTERN_MESSAGE, paramName);
		}

		if ((expression.Options & RegexOptions.NonBacktracking) == 0)
		{
			throw new ArgumentException(NOT_LINEAR_TIME_MESSAGE, paramName);
		}
	}

	// A compiled expression is used as it is, so what the redactor would give a pattern of its own is asked of it here: a bound on the time it can take, and the order that the masking of the captures needs.
	private static void CheckBoundedAndLeftToRight(Regex expression, string paramName)
	{
		// The linear-time engine keeps only the last capture of a group that repeats, so a secret of an earlier repetition would stay in the line.
		if ((expression.Options & RegexOptions.NonBacktracking) != 0)
		{
			throw new ArgumentException(NON_BACKTRACKING_MESSAGE, paramName);
		}

		if (expression.MatchTimeout == Regex.InfiniteMatchTimeout)
		{
			throw new ArgumentException(NO_MATCH_TIMEOUT_MESSAGE, paramName);
		}

		if ((expression.Options & RegexOptions.RightToLeft) != 0)
		{
			throw new ArgumentException(RIGHT_TO_LEFT_MESSAGE, paramName);
		}
	}

	// Asking the redactor to compile the pattern leaves the expression in its cache for the first snapshot, and refuses a pattern that is not a regular expression.
	private static void CheckCompilesAsSecretPattern(string pattern, string paramName)
	{
		try
		{
			_ = ConfigRedactor.CompileExtras([pattern]);
		}
		catch (ArgumentException)
		{
			// The redactor chains the parser's exception, which quotes the pattern, so it is not chained again.
			throw new ArgumentException(INVALID_PATTERN_MESSAGE, paramName);
		}
	}
}
