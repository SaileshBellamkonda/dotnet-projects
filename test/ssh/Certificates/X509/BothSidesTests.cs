// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>A client and a server of one name in one container that both add the X.509 algorithms.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BothSidesTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-054")]
	public void X509Algorithms_OnBothSides_AreNoProblem(bool clientFirst)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() => services.AddSshClient().ConfigureAlgorithms(static algorithms => algorithms
			.AddX509Algorithms("tests").AddX509Algorithms("tests")),
			() => services.AddSshServer().ConfigureAlgorithms(static algorithms => algorithms
			.AddX509Algorithms("tests").AddX509Algorithms("tests")),
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-053")]
	public void X509Algorithms_WithOtherLimitsForTheServer_StopTheHost()
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureAlgorithms(static algorithms => algorithms.AddX509Algorithms("tests", static limits => limits.MaximumCertificates = 10));
		services.AddSshServer().ConfigureAlgorithms(static algorithms => algorithms.AddX509Algorithms("tests", static limits => limits.MaximumCertificates = 2));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotEmpty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}
}
