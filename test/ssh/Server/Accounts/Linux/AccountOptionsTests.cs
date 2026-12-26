// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The settings of a server with accounts.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AccountOptionsTests
{
	/// <summary>TC-ACCOUNTS-073: the minimum time of a refusal can be raised and not lowered.</summary>
	/// <param name="seconds">What is set.</param>
	/// <param name="used">What is used.</param>
	[Theory]
	[InlineData(0, 4)]
	[InlineData(1, 4)]
	[InlineData(4, 4)]
	[InlineData(30, 30)]
	[Trait("Case", "TC-ACCOUNTS-073")]
	public void MinimumRefusalTime_Set_IsNeverShorterThanTheDefault(int seconds, int used) =>
		Assert.Equal(
			TimeSpan.FromSeconds(used),
			new SshOperatingSystemAccountOptions { MinimumRefusalTime = TimeSpan.FromSeconds(seconds) }.MinimumRefusalTime);
}
