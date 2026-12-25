// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Profiles.Cnsa;

/// <summary>A client and a server of one name in one container that both apply the profile.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BothSidesTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-054")]
	public void Profile_OnBothSides_IsNoProblem(bool clientFirst)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() => services.AddSshClient().UseCnsaProfile("tests").UseCnsaProfile("tests"),
			() => services.AddSshServer().UseCnsaProfile("tests"),
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}
}
