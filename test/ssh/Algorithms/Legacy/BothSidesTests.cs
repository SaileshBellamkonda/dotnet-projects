// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>The legacy algorithms added twice, as a client and a server of one name in one container do.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BothSidesTests
{
	[Fact]
	[Trait("Case", "TC-FEAT-054")]
	public void LegacyAlgorithms_AddedTwice_AreNoProblem()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(static algorithms => algorithms.AddLegacyAlgorithms("tests"));
		services.AddSshClient().ConfigureAlgorithms(static algorithms => algorithms.AddLegacyAlgorithms("tests"));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}
}
