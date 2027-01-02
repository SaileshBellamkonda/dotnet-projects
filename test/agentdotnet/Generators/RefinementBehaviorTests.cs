// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.AgentDotNet.Generators;

/// <summary>
/// The sample types as the compiler completed them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefinementBehaviorTests
{
	[Fact]
	public void Constructor_ValidValue_HoldsTheValue()
	{
		Assert.Equal(3, new Positive(3).Value);
		Assert.Equal("a@b", new Address("a@b").Value);
	}

	[Fact]
	public void Constructor_InvalidValue_Throws()
	{
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new Positive(0));

		Assert.Equal("value", exception.ParamName);
		Assert.Throws<ArgumentException>(() => new Address("nobody"));
	}

	[Fact]
	public void Deserialize_GoesThroughTheConstructor()
	{
		Assert.Equal(5, JsonSerializer.Deserialize<Positive>("""{"Value":5}""").Value);
		Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<Positive>("""{"Value":-5}"""));
		Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<Positive>("{}"));
	}

	[Fact]
	public void Generator_YieldsOnlyValidValues() =>
		CsCheck.Check.Sample(Positive.Generator, static positive => positive.Value > 0, iter: 200);
}
