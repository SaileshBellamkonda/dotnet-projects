// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>A client and a server of one name in one container that both add TCP forwarding.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BothSidesTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-054")]
	public void TcpForwarding_OnBothSides_IsNoProblem(bool clientFirst)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() => services.AddSshClient().ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding("tests").AddTcpForwarding("tests")),
			() => services.AddSshServer().ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding("tests").AddTcpForwarding("tests")),
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
	}
}
