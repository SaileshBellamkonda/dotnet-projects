// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Proves the <c>@name@key</c> entity-addressing convention: that it agrees with the schema's
/// <c>IS_ENTITY</c> generated column on every input, and that a key containing <c>@</c> round-trips.
/// </summary>
/// <remarks>
/// <strong>Agreement with the database is the whole point of this file.</strong> A C# rule that disagreed with
/// <c>INSTANCE_ID LIKE '@%@%'</c> would not fail loudly — an id the engine called an entity but the database did
/// not would be filed in the workflow pool, be invisible to the entity index and dispatcher, and be claimed by a
/// workflow dispatcher with no registration for it. <see cref="MatchesTheSchemaPredicate"/> below is the SQL rule
/// written out independently, so the two are compared rather than assumed equal.
/// <para>
/// The <c>@</c>-in-key cases are an explicit requirement of the conformance kit, pinned here at the
/// level where the rule actually lives.
/// </para>
/// </remarks>
public sealed class EntityInstanceIdTests
{
	[Theory]
	[InlineData("@counter@abc", true)] // The ordinary case.
	[InlineData("@counter@tenant@42", true)] // A key containing the separator.
	[InlineData("@@", true)] // Empty name and empty key: '%' matches the empty string, so SQL says yes.
	[InlineData("@a@", true)] // Empty key.
	[InlineData("@@a", true)] // Empty name.
	[InlineData("@counter", false)] // THE ONE THAT MATTERS: no second separator, so the database says workflow.
	[InlineData("@", false)]
	[InlineData("counter@abc", false)] // Does not start with the separator.
	[InlineData("plain-workflow", false)]
	[InlineData("", false)]
	[InlineData(null, false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsEntity_AgreesWithTheSchemasGeneratedColumn(string? instanceId, bool expected)
	{
		Assert.Equal(expected, EntityInstanceId.IsEntity(instanceId));

		// Compared against the SQL predicate written out independently, not merely asserted to match it.
		Assert.Equal(MatchesTheSchemaPredicate(instanceId), EntityInstanceId.IsEntity(instanceId));
	}

	[Theory]
	[InlineData("counter", "abc")]
	[InlineData("counter", "tenant@42")] // An explicit requirement: a key may contain '@'.
	[InlineData("counter", "@leading")]
	[InlineData("counter", "trailing@")]
	[InlineData("counter", "@")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FormatThenTryParse_RoundTripsIncludingKeysContainingTheSeparator(string name, string key)
	{
		string instanceId = EntityInstanceId.Format(name, key);

		Assert.True(EntityInstanceId.IsEntity(instanceId));
		Assert.True(EntityInstanceId.TryParse(instanceId, out string? parsedName, out string? parsedKey));
		Assert.Equal(name, parsedName);
		Assert.Equal(key, parsedKey);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_NameContainingTheSeparator_Throws()
	{
		// It would compose an id that parses back as a different name and key — a silent round-trip violation,
		// which is worse than a rejected registration.
		ArgumentException exception = Assert.Throws<ArgumentException>(() => EntityInstanceId.Format("a@b", "key"));

		Assert.Equal("name", exception.ParamName);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryParse_SplitsOnTheFirstSeparatorAfterThePrefix_SoTheKeyKeepsTheRest()
	{
		Assert.True(EntityInstanceId.TryParse("@counter@tenant@42", out string? name, out string? key));

		Assert.Equal("counter", name);
		Assert.Equal("tenant@42", key);
	}

	[Theory]
	[InlineData("@counter")]
	[InlineData("plain-workflow")]
	[InlineData(null)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TryParse_NonEntityId_ReturnsFalseAndNulls(string? instanceId)
	{
		Assert.False(EntityInstanceId.TryParse(instanceId, out string? name, out string? key));

		Assert.Null(name);
		Assert.Null(key);
	}

	[Theory]
	[InlineData("counter", "", "key")]
	[InlineData("", "abc", "name")]
	[InlineData("a.b", "abc", "name")]
	[InlineData("counter", "a/b", "key")]
	[InlineData("counter", "a b", "key")]
	[InlineData("counter", "a%2Fb", "key")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_ANameOrKeyOutsideTheInstanceIdRule_ThrowsNamingTheParameter(string name, string key, string expectedParameter)
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => EntityInstanceId.Format(name, key));

		Assert.Equal(expectedParameter, exception.ParamName);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_AComposedIdOfMoreThan255Characters_Throws()
	{
		string name = new('n', 128);

		Assert.Equal(255, EntityInstanceId.Format(name, new string('k', 125)).Length);
		Assert.Throws<ArgumentException>(() => EntityInstanceId.Format(name, new string('k', 126)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_ANameOrKeyOfLettersFromAnyScript_RoundTrips()
	{
		string instanceId = EntityInstanceId.Format("Заказ", "日本語:३");

		Assert.True(EntityInstanceId.TryParse(instanceId, out string? name, out string? key));
		Assert.Equal("Заказ", name);
		Assert.Equal("日本語:३", key);
	}

	/// <summary>The schema's <c>INSTANCE_ID LIKE '@%@%'</c>, written out independently of the implementation under test.</summary>
	/// <param name="instanceId">The id to test.</param>
	/// <returns>What PostgreSQL's generated column would compute.</returns>
	/// <remarks><c>LIKE '@%@%'</c> is: a literal <c>@</c>, any run of characters (possibly empty), another literal <c>@</c>, then any run (possibly empty).</remarks>
	private static bool MatchesTheSchemaPredicate(string? instanceId)
	{
		if (instanceId is null || instanceId.Length < 2 || instanceId[0] != '@')
		{
			return false;
		}

		for (int i = 1; i < instanceId.Length; i++)
		{
			if (instanceId[i] == '@')
			{
				return true;
			}
		}

		return false;
	}
}
