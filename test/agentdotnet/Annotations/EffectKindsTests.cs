// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Annotations;

/// <summary>
/// Tests for <see cref="EffectKinds"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EffectKindsTests
{
	// The numbers are pinned: an analyzer reads them from compiled attributes, not from the names.
	[Theory]
	[InlineData(EffectKinds.None, "None", 0)]
	[InlineData(EffectKinds.Database, "Database", 1)]
	[InlineData(EffectKinds.Network, "Network", 2)]
	[InlineData(EffectKinds.FileSystem, "FileSystem", 4)]
	[InlineData(EffectKinds.ExternalState, "ExternalState", 8)]
	[InlineData(EffectKinds.Clock, "Clock", 16)]
	[InlineData(EffectKinds.Randomness, "Randomness", 32)]
	[InlineData(EffectKinds.Process, "Process", 64)]
	[InlineData(EffectKinds.Unknown, "Unknown", 128)]
	public void Value_Member_HasNameAndNumber(EffectKinds kind, string name, int number)
	{
		Assert.Equal(name, kind.ToString());
		Assert.Equal(number, (int)kind);
	}

	[Fact]
	public void Values_All_AreTheNineMembers() => Assert.Equal(9, Enum.GetValues<EffectKinds>().Length);

	[Fact]
	public void Type_Declaration_IsFlags() => Assert.NotNull(typeof(EffectKinds).GetCustomAttribute<FlagsAttribute>());
}
