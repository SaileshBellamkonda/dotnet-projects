// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The size limits that apply while a template is read.
/// </summary>
/// <remarks>
/// <para>
/// Every limit has a default that lies well above the largest value seen in the bundled template collection. A caller
/// overrides a limit with a <see langword="with"/> expression. A value of zero or less is invalid; the method that
/// receives the options throws <see cref="ArgumentOutOfRangeException"/> naming the property before it does any work.
/// Exceeding a limit fails closed: the template is rejected with a diagnostic.
/// </para>
/// </remarks>
/// <seealso cref="TemplateOptions"/>
public sealed record TemplateLimits
{
	/// <summary>
	/// Gets the limits with all defaults.
	/// </summary>
	/// <value>A shared instance with the default value of every limit.</value>
	public static TemplateLimits Default { get; } = new();

	/// <summary>
	/// Gets the longest template text, in characters, that is read; a leading byte-order mark counts.
	/// </summary>
	/// <value>The limit in characters; 262,144 by default. A longer text is reported as TX0001.</value>
	public int MaxTemplateChars { get; init; } = 262_144;

	/// <summary>
	/// Gets the largest number of fields a template may declare.
	/// </summary>
	/// <value>The limit; 512 by default. One more field is reported as TX0110.</value>
	public int MaxFields { get; init; } = 512;

	/// <summary>
	/// Gets the largest number of states a template may declare.
	/// </summary>
	/// <value>The limit; 64 by default. One more state is reported as TX0205.</value>
	public int MaxStates { get; init; } = 64;

	/// <summary>
	/// Gets the largest number of rules a template may declare in all states together.
	/// </summary>
	/// <value>The limit; 4,096 by default. One more rule is reported as TX0218.</value>
	public int MaxRules { get; init; } = 4_096;

	/// <summary>
	/// Gets the largest number of rules a single state may declare.
	/// </summary>
	/// <value>The limit; 1,024 by default. One more rule in a state is reported as TX0219.</value>
	public int MaxRulesPerState { get; init; } = 1_024;

	/// <summary>
	/// Gets the longest pattern literal, in characters, of a field, a fragment or a rule.
	/// </summary>
	/// <value>
	/// The limit; 4,096 by default. The length is that of the decoded text, where a doubled backtick counts one. A longer
	/// literal is reported as TX0302.
	/// </value>
	public int MaxPatternChars { get; init; } = 4_096;

	/// <summary>
	/// Gets the longest expanded pattern of a rule, a fragment or a field, in characters.
	/// </summary>
	/// <value>
	/// The limit; 16,384 by default. The expanded pattern of a rule is its literal with each field reference replaced by the
	/// field's named capture group and each fragment reference by the fragment in a group, without the anchor wrapper; a fragment
	/// or a field pattern that refers to fragments is expanded the same way. A longer one is reported as TX0303.
	/// </value>
	public int MaxExpandedPatternChars { get; init; } = 16_384;

	/// <summary>
	/// Gets the longest field or state name, in characters.
	/// </summary>
	/// <value>The limit; 64 by default. A longer name is reported as TX0103 or TX0202.</value>
	public int MaxNameChars { get; init; } = 64;

	/// <summary>
	/// Throws when a limit is not greater than zero.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when a limit is zero or negative.</exception>
	internal void Validate()
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxTemplateChars);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxFields);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxStates);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxRules);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxRulesPerState);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPatternChars);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxExpandedPatternChars);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxNameChars);
	}
}
