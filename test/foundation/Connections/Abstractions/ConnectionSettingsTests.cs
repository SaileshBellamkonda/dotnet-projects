// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionSettingsTests
{
	private const string SECRET = "Zq9Mark";

	// The keys compare without case, also when the host built the dictionary with a comparer that does not.
	[Theory]
	[InlineData("auth:kind")]
	[InlineData("Auth:Kind")]
	[InlineData("AUTH:KIND")]
	public void GetRequired_FindsAKeyWithoutRegardToCase(string key)
	{
		ConnectionDefinition connection = new()
		{
			Name = "crm",
			Type = "http",
			Settings = new Dictionary<string, string>(StringComparer.Ordinal) { ["Auth:kind"] = "basic" },
		};

		Assert.Equal("basic", connection.GetRequired(key));
	}

	[Fact]
	public void Readers_OfAValueThatIsThere_GiveIt()
	{
		ConnectionDefinition connection = Definition(("flag", "True"), ("count", "-12"), ("wait", "00:01:30"), ("text", "x"));

		Assert.Equal("x", connection.GetOptional("text"));
		Assert.True(connection.GetBoolean("flag"));
		Assert.Equal(-12, connection.GetInt32("count"));
		Assert.Equal(TimeSpan.FromSeconds(90), connection.GetTimeSpan("wait"));
	}

	[Fact]
	public void Readers_OfAMissingValue_GiveTheDefault()
	{
		ConnectionDefinition connection = Definition();

		Assert.Null(connection.GetOptional("text"));
		Assert.True(connection.GetBoolean("flag", defaultValue: true));
		Assert.Equal(7, connection.GetInt32("count", 7));
		Assert.Equal(TimeSpan.FromSeconds(5), connection.GetTimeSpan("wait", TimeSpan.FromSeconds(5)));
		Assert.Empty(connection.GetList("scopes"));
	}

	// A list is what configuration binding makes of an array: one key for each number. The order is the numeric one.
	[Fact]
	public void GetList_GivesTheNumberedItemsInTheOrderOfTheNumbers()
	{
		ConnectionDefinition connection = Definition(("Scopes:10", "c"), ("scopes:2", "b"), ("scopes:0", "a"), ("scopesX:1", "no"));

		Assert.Equal(["a", "b", "c"], connection.GetList("scopes"));
	}

	[Fact]
	public void GetRequired_OfAMissingValue_NamesTheConnectionAndTheKey()
	{
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => Definition(("other", SECRET)).GetRequired("baseAddress"));

		AssertNames(failure);
		Assert.DoesNotContain(SECRET, failure.ToString(), StringComparison.Ordinal);
	}

	// A value that cannot be read can be a secret in the wrong place, so no message and no inner exception quotes it.
	[Theory]
	[InlineData("bool")]
	[InlineData("int")]
	[InlineData("time")]
	public void Readers_OfAMalformedValue_NameTheConnectionAndTheKeyAndNotTheValue(string reader)
	{
		ConnectionDefinition connection = Definition(("baseAddress", SECRET));

		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => _ = reader switch
		{
			"bool" => (object)connection.GetBoolean("baseAddress"),
			"int" => connection.GetInt32("baseAddress"),
			_ => connection.GetTimeSpan("baseAddress"),
		});

		AssertNames(failure);
		Assert.DoesNotContain(SECRET, failure.ToString(), StringComparison.OrdinalIgnoreCase);
	}

	private static void AssertNames(InvalidOperationException failure)
	{
		Assert.Contains("crm", failure.Message, StringComparison.Ordinal);
		Assert.Contains("baseAddress", failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	private static ConnectionDefinition Definition(params (string Key, string Value)[] settings) => new()
	{
		Name = "crm",
		Type = "http",
		Settings = settings.ToDictionary(static setting => setting.Key, static setting => setting.Value, StringComparer.OrdinalIgnoreCase),
	};
}
