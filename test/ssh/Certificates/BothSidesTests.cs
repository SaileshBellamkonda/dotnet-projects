// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Certificates;

/// <summary>A client and a server of one name in one container that both add the certificate algorithms.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BothSidesTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-054")]
	public void CertificateAlgorithms_OnBothSides_AreNoProblem(bool clientFirst)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() => services.AddSshClient().ConfigureAlgorithms(static algorithms => algorithms
			.AddCertificates("tests").AddCertificates("tests")
			.AddWeakCertificateAlgorithms("tests").AddWeakCertificateAlgorithms("tests")),
			() => services.AddSshServer().ConfigureAlgorithms(static algorithms => algorithms
			.AddCertificates("tests").AddCertificates("tests")
			.AddWeakCertificateAlgorithms("tests").AddWeakCertificateAlgorithms("tests")),
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}
}
