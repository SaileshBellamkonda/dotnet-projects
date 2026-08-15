// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// The tokens a durable entity publishes in its custom status, and the rule that makes them queryable.
/// </summary>
/// <remarks>
/// An entity is an ordinary workflow instance, so a store has no entity table to interrogate: everything a
/// dashboard needs to know about one — does it exist, is it locked, does it have work waiting — has to be
/// answerable from the columns an ordinary execution already has. Custom status is the one free-form column, so
/// that is where it goes.
/// <para>
/// <strong>The rule is that a field is written only when it is meaningful.</strong> Absent means false, unlocked
/// or zero; there is no <c>"entityExists":false</c>, no <c>"lockedBy":null</c> and no
/// <c>"backlogQueueSize":0</c>. That is what makes "empty entity" expressible as the absence of all three, which is the
/// predicate the cleanup listing is built on.
/// </para>
/// <para>
/// <strong>These constants are the writer's half of a contract whose reader is SQL.</strong> The entity routines in
/// <c>database/postgresql/workflow.pgsql</c> read the custom status as JSON and look for these three fields of the
/// object: <c>entityExists</c> the boolean <c>true</c>, <c>lockedBy</c> a string, <c>backlogQueueSize</c> a number.
/// The compiler cannot check that coupling, so the script names this type and <c>EntityStatusTokensTests</c> pins the
/// spellings. Changing one without the other silently makes every entity invisible to every query. A status that is
/// not JSON is read as no entity, and is never taken for an empty one.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md); LOCKED_BY needs the underscore for readability across its two words.")]
public static class EntityStatusTokens
{
	/// <summary>Present in the custom status exactly when the entity has state.</summary>
	/// <remarks>The existence test. Written when state is non-null and omitted entirely otherwise, never written as <c>false</c>.</remarks>
	public const string EXISTS = "\"entityExists\":true";

	/// <summary>Prefixes the instance id currently holding the entity's critical section.</summary>
	/// <remarks>Omitted entirely when the entity is unlocked, so its presence alone is the lock test.</remarks>
	public const string LOCKED_BY = "\"lockedBy\":\"";

	/// <summary>Prefixes the number of operations waiting to be applied.</summary>
	/// <remarks>Omitted when nothing is queued, so its presence alone means work is outstanding.</remarks>
	public const string BACKLOG = "\"backlogQueueSize\":";
}
