// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>A transport name added a second time with something else must not be dropped without a word.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecondAddTests
{
	private const string OWNER = "tests";
	private const string NAME = "second@example.com";

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FEAT-053")]
	public void AnotherTransportOfTheSameName_IsAProblem(bool again)
	{
		ServiceCollection services = new();
		services.AddSshServer().AddAdministrationTransport(OWNER, NAME, First).AddAdministrationTransport(OWNER, NAME, again ? Second : First);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(again, provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems.Count > 0);
	}

	// The factories are never run: these tests read only what the verb recorded.
	private static ISshAdministrationTransport First(IServiceProvider provider) => throw new NotSupportedException();

	private static ISshAdministrationTransport Second(IServiceProvider provider) => throw new NotSupportedException();
}
