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

	private static ConnectionDefinition Definition(string name, params string[] allowedSteps) => new() { Name = name, Type = "http", AllowedSteps = allowedSteps };
}
