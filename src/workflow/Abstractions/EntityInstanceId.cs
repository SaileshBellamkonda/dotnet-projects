// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The <c>@name@key</c> addressing convention that makes a workflow instance a durable entity.
/// </summary>
/// <remarks>
/// A durable entity is an ordinary workflow instance whose id follows this convention; there is no separate
/// storage model for one. The id is what every routing decision keys off — which claim pool an instance belongs
/// to, and which notification channel a message wakes.
/// <para>
/// <strong>This is the one definition, and it matches the schema exactly.</strong> PostgreSQL computes the same
/// answer in a generated column, <c>IS_ENTITY BOOLEAN GENERATED ALWAYS AS (INSTANCE_ID LIKE '@%@%') STORED</c>,
/// and repeats the predicate inline at five more sites. A C# rule that disagreed with it would not fail loudly:
/// an id the engine called an entity but the database did not would be filed in the workflow pool, be invisible
/// to the entity index and the entity dispatcher, and be claimed by a workflow dispatcher that has no
/// registration for it. <c>@name</c> with no second <c>@</c> is exactly that id, which is why
/// <see cref="IsEntity"/> requires the second one rather than testing the first character alone.
/// </para>
/// <para>
/// <strong>A key may contain <c>@</c>; a name may not.</strong> The split is on the first <c>@</c> after the
/// leading one, and everything after it is the key verbatim — so <c>@counter@tenant@42</c> is the entity
/// <c>counter</c> with key <c>tenant@42</c>. That asymmetry is what makes the round-trip total, and it is why
/// <see cref="Format"/> rejects a name containing <c>@</c>: it would parse back as a different name and key.
/// </para>
/// <para>
/// <strong>A name and a key follow <see cref="InstanceIdRule"/>.</strong> Each holds letters, combining marks, decimal
/// digits and <c>-</c>, <c>_</c>, <c>:</c> and <c>@</c> (the name without <c>@</c>). A name is 1 to
/// <see cref="InstanceIdRule.MAXIMUM_ENTITY_NAME_LENGTH"/> characters, a key 1 to
/// <see cref="InstanceIdRule.MAXIMUM_LENGTH"/>, and the composed id is at most <see cref="InstanceIdRule.MAXIMUM_LENGTH"/>.
/// <see cref="Format"/> enforces it, so every caller that composes an id — workflow code, the client and the REST
/// routes — gets the same refusal. <see cref="IsEntity"/> and <see cref="TryParse"/> stay as permissive as the schema
/// and apply no rule: they read ids, and an id that predates the rule must stay readable.
/// </para>
/// </remarks>
public static class EntityInstanceId
{
	/// <summary>The character that both prefixes an entity id and separates its name from its key.</summary>
	public const char SEPARATOR = '@';

	/// <summary>Reports whether an instance id addresses a durable entity.</summary>
	/// <param name="instanceId">The instance id to test, which may be <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="instanceId"/> follows the <c>@name@key</c> convention; otherwise <see langword="false"/>.</returns>
	/// <remarks>
	/// Equivalent to the schema's <c>INSTANCE_ID LIKE '@%@%'</c>, including its edge cases: an empty name and an
	/// empty key both match, because <c>%</c> matches the empty string. Deliberately permissive for that reason —
	/// this answers "which pool does this belong to", and the answer must agree with the database on every input,
	/// including ones no sensible caller would construct.
	/// </remarks>
	public static bool IsEntity([NotNullWhen(true)] string? instanceId)
		=> instanceId is { Length: >= 2 } && instanceId[0] == SEPARATOR && instanceId.IndexOf(SEPARATOR, 1) >= 1;

	/// <summary>Composes an entity instance id from its name and key.</summary>
	/// <param name="name">The entity's registered name. Must follow <see cref="InstanceIdRule"/> and not contain <see cref="SEPARATOR"/>.</param>
	/// <param name="key">The entity's key. Must follow <see cref="InstanceIdRule"/>; may contain <see cref="SEPARATOR"/>.</param>
	/// <returns>The composed instance id.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="key"/> breaks <see cref="InstanceIdRule"/>, or the composed id is longer than <see cref="InstanceIdRule.MAXIMUM_LENGTH"/>. The message never holds the value.</exception>
	public static string Format(string name, string key)
	{
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(key);

		if (!InstanceIdRule.TryValidateEntityName(name, nameof(name), out string? reason))
		{
			throw new ArgumentException(reason, nameof(name));
		}

		if (!InstanceIdRule.TryValidateEntityKey(key, nameof(key), out reason))
		{
			throw new ArgumentException(reason, nameof(key));
		}

		if (name.Length + key.Length + 2 > InstanceIdRule.MAXIMUM_LENGTH)
		{
			throw new ArgumentException(
				$"The entity id composed from the name and the key must be at most {InstanceIdRule.MAXIMUM_LENGTH} characters.",
				nameof(key));
		}

		return string.Concat(stackalloc char[] { SEPARATOR }, name, stackalloc char[] { SEPARATOR }, key);
	}

	/// <summary>Splits an entity instance id back into its name and key.</summary>
	/// <param name="instanceId">The instance id to split, which may be <see langword="null"/>.</param>
	/// <param name="name">On success, the entity's name; otherwise <see langword="null"/>.</param>
	/// <param name="key">On success, the entity's key, verbatim including any <see cref="SEPARATOR"/> it contains; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> if <paramref name="instanceId"/> was an entity id; otherwise <see langword="false"/>.</returns>
	public static bool TryParse(
		[NotNullWhen(true)] string? instanceId,
		[NotNullWhen(true)] out string? name,
		[NotNullWhen(true)] out string? key)
	{
		// The null test is spelled out alongside IsEntity rather than left to its [NotNullWhen] annotation, which
		// the null analyzer does not carry through a negated call.
		if (instanceId is null || !IsEntity(instanceId))
		{
			name = null;
			key = null;
			return false;
		}

		int separator = instanceId.IndexOf(SEPARATOR, 1);
		name = instanceId[1..separator];
		key = instanceId[(separator + 1)..];
		return true;
	}
}
