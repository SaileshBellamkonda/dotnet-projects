// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>A client and a server of one name in one container that both turn the draft algorithms on.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BothSidesTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-054")]
	public void DraftAlgorithms_OnBothSides_AreNoProblem(bool clientFirst)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() => services.AddSshClient().ConfigureAlgorithms(static algorithms => algorithms
			.AddMlDsa("tests").AddMlDsa("tests")
			.AddCompositeSignatures("tests").AddCompositeSignatures("tests")
			.AddPureMlKem("tests").AddPureMlKem("tests")),
			() => services.AddSshServer().ConfigureAlgorithms(static algorithms => algorithms
			.AddMlDsa("tests").AddMlDsa("tests")
			.AddCompositeSignatures("tests").AddCompositeSignatures("tests")
			.AddPureMlKem("tests").AddPureMlKem("tests")),
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-054")]
	public void Cnsa2Profile_OnBothSides_IsNoProblem(bool clientFirst)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() => services.AddSshClient().UseCnsa2Profile("tests").UseCnsa2Profile("tests"),
			() => services.AddSshServer().UseCnsa2Profile("tests"),
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}
}
