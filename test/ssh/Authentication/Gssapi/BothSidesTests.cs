// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Authentication.Gssapi.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>A client and a server of one name in one container that both add GSS-API key exchange.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BothSidesTests
{
	[Fact]
	[Trait("Case", "TC-FEAT-054")]
	public void GssKeyExchange_WithOneMechanism_IsNoProblem() => Assert.Empty(Problems(new GssMechanismDouble(), static mechanism => mechanism));

	// The client's mechanism would serve the server's exchanges.
	[Fact]
	[Trait("Case", "TC-FEAT-053")]
	public void GssKeyExchange_WithAnotherMechanismForTheServer_StopsTheHost() =>
		Assert.NotEmpty(Problems(new GssMechanismDouble(), static _ => new GssMechanismDouble()));

	private static IReadOnlyList<SshFeatureFinding> Problems(ISshGssMechanism client, Func<ISshGssMechanism, ISshGssMechanism> server)
	{
		ServiceCollection services = new();
		services.AddSshClient().ConfigureAlgorithms(algorithms => algorithms.AddGssKeyExchange("tests", client));
		services.AddSshServer().ConfigureAlgorithms(algorithms => algorithms.AddGssKeyExchange("tests", server(client)));
		using ServiceProvider provider = services.BuildServiceProvider();

		return provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems;
	}
}
