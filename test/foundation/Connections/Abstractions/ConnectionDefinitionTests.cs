// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionDefinitionTests
{
	[Theory]
	[InlineData("a")]
	[InlineData("Crm.api_v2-eu")]
	[InlineData("0123456789012345678901234567890123456789012345678901234567890123")]
	public void Name_OfTheAllowedCharactersAndLength_IsKept(string name) => Assert.Equal(name, Definition(name).Name);

	// 1 to 64 of the ASCII letters and digits, ".", "_" and "-". The last name is one character too long.
	[Theory]
	[InlineData("")]
	[InlineData("a b")]
	[InlineData("a/b")]
	[InlineData("a:b")]
	[InlineData("caf\u00e9")]
	[InlineData("a\n")]
	[InlineData("01234567890123456789012345678901234567890123456789012345678901234")]
	public void Name_OutsideTheRule_IsRefused(string name) => Assert.ThrowsAny<ArgumentException>(() => Definition(name));

	// An empty list admits every caller, one without a name included.
	[Theory]
	[InlineData("Mail/Send")]
	[InlineData(null)]
	public void AllowsStep_WithoutAList_AdmitsEveryCaller(string? stepName) => Assert.True(Definition("crm").AllowsStep(stepName));

	// A name is matched whole, a "*" stands for any text, and the service key prefix of a registered name is part of it.
	[Theory]
	[InlineData("Mail/Send", "Mail/Send", true)]
	[InlineData("Mail/Send", "Mail/SendBulk", false)]
	[InlineData("Mail/Send", "Mail", false)]
	[InlineData("Mail/*", "Mail/Send", true)]
	[InlineData("Mail/*", "Http/Get", false)]
	[InlineData("*/Send", "Mail/Send", true)]
	[InlineData("*", "Http/Get", true)]
	[InlineData("lab/Mail/Send", "lab/Mail/Send", true)]
	[InlineData("lab/*", "lab/Mail/Send", true)]
	[InlineData("Mail/*", "lab/Mail/Send", false)]
	[InlineData("Mail/Send", "lab/Mail/Send", false)]
	public void AllowsStep_WithAList_AdmitsTheNamesThatMatch(string allowed, string stepName, bool expected) =>
		Assert.Equal(expected, Definition("crm", allowed).AllowsStep(stepName));

	[Fact]
	public void AllowsStep_WithAList_AdmitsAStepThatAnyEntryMatches() => Assert.True(Definition("crm", "Http/Get", "Mail/Send").AllowsStep("Mail/Send"));

	[Theory]
	[InlineData("Mail/Send")]
	[InlineData("*")]
	public void AllowsStep_WithAListAndNoName_Refuses(string allowed) => Assert.False(Definition("crm", allowed).AllowsStep(null));

	// A guarded type belongs to the step library that owns the prefixes. Its own steps follow the list as usual; any other step needs a list that names it.
	[Theory]
	[InlineData("Mail/Send", new string[0], true)]
	[InlineData("Http/Get", new string[0], false)]
	[InlineData("Connections/Test", new string[0], false)]
	[InlineData("mail/Send", new string[0], false)]
	[InlineData("Http/Get", new[] { "Http/Get" }, true)]
	[InlineData("Http/Get", new[] { "Http/*" }, true)]
	[InlineData("Http/Get", new[] { "Mail/*" }, false)]
	[InlineData("Mail/Send", new[] { "Http/Get" }, false)]
	[InlineData("Mail/Send", new[] { "Mail/Send" }, true)]
	[InlineData(null, new string[0], false)]
	[InlineData(null, new[] { "*" }, false)]
	public void AllowsStep_OfAGuardedType_AsksAListOfEveryStepButTheOwners(string? stepName, string[] allowed, bool expected) =>
		Assert.Equal(expected, (Definition("crm", allowed) with { OwnerStepPrefixes = ["Mail/"] }).AllowsStep(stepName));

	// A step library that was added under a service key registers its prefixes with that key.
	[Theory]
	[InlineData("lab/Mail/Send", true)]
	[InlineData("Mail/Send", false)]
	public void AllowsStep_OfAKeyedOwnerPrefix_AdmitsTheKeyedStepsOnly(string stepName, bool expected) =>
		Assert.Equal(expected, (Definition("crm") with { OwnerStepPrefixes = ["lab/Mail/"] }).AllowsStep(stepName));

	// Only "*" stands for other characters, any number of them; the rest is compared as written.
	[Theory]
	[InlineData("a*b*c", "a-b-b-c", true)]
	[InlineData("a*b*c", "acb", false)]
	[InlineData("**", "", true)]
	[InlineData("Mail/?", "Mail/S", false)]
	[InlineData("Mail/?", "Mail/?", true)]
	[InlineData("mail/*", "Mail/Send", false)]
	[InlineData("Mail/Send*", "Mail/Send", true)]
	public void AllowsStep_MatchesThePatternByTheCharacter(string allowed, string stepName, bool expected) =>
		Assert.Equal(expected, Definition("crm", allowed).AllowsStep(stepName));

	// Many stars against a long name that cannot match: a matcher that backtracks without limit would not come back.
	[Fact]
	public void AllowsStep_OfAPatternWithManyStars_Ends() =>
		Assert.False(Definition("crm", string.Concat(Enumerable.Repeat("*a", 200)) + "b").AllowsStep(new string('a', 2000)));

	// A connection is often logged; its settings and lists stay out of the text.
	[Fact]
	public void ToString_GivesTheNameAndTheTypeAndNoSetting()
	{
		ConnectionDefinition connection = Definition("crm", "Mail/Zq9Step") with
		{
			Settings = new Dictionary<string, string> { ["Zq9Key"] = "Zq9Value" },
			OwnerStepPrefixes = ["Zq9Owner/"],
		};

		Assert.Equal("ConnectionDefinition { Name = crm, Type = http }", connection.ToString());
	}

	// The definition keeps a copy, so that a later change of what the host passed in changes nothing.
	[Fact]
	public void Definition_KeepsACopyOfWhatItWasGiven()
	{
		Dictionary<string, string> settings = new(StringComparer.Ordinal) { ["Kind"] = "basic" };
		List<string> allowed = ["Mail/Send"];
		ConnectionDefinition connection = new() { Name = "crm", Type = "http", Settings = settings, AllowedSteps = allowed };

		settings["Kind"] = "changed";
		allowed.Add("*");

		Assert.Equal("basic", connection.Settings["KIND"]);
		Assert.False(connection.AllowsStep("Http/Get"));
	}

	[Fact]
	public void Settings_WithTwoKeysThatDifferInCaseOnly_AreRefused()
	{
		ArgumentException failure = Assert.Throws<ArgumentException>(
			static () => new ConnectionDefinition { Name = "crm", Type = "http", Settings = new Dictionary<string, string> { ["kind"] = "Zq9One", ["Kind"] = "Zq9Two" } });

		Assert.DoesNotContain("Zq9", failure.Message, StringComparison.Ordinal);
	}

	private static ConnectionDefinition Definition(string name, params string[] allowedSteps) => new() { Name = name, Type = "http", AllowedSteps = allowedSteps };
}
