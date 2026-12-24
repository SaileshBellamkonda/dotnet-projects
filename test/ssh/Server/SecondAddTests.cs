// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server;

/// <summary>A name added a second time with something else must not be dropped without a word.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecondAddTests
{
	private const string OWNER = "tests";
	private const string NAME = "second@example.com";

	[Theory]
	[InlineData("client-method")]
	[InlineData("server-method")]
	[InlineData("authorization-policy")]
	[Trait("Case", "TC-FEAT-053")]
	public void AnotherFactoryOfTheSameName_IsAProblem(string verb)
	{
		Assert.Empty(Problems(verb, again: false));
		Assert.NotEmpty(Problems(verb, again: true));
	}

	// The factories are never run: the start-up check does that, and these tests read only what the verbs recorded.
	private static IReadOnlyList<SshFeatureFinding> Problems(string verb, bool again)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient();
		ISshServerBuilder server = services.AddSshServer();

		switch (verb)
		{
			case "client-method":
				client.AddAuthenticationMethod(OWNER, NAME, First).AddAuthenticationMethod(OWNER, NAME, again ? Second : First);
				break;
			case "server-method":
				server.AddAuthenticationMethod(OWNER, NAME, FirstOfTheServer).AddAuthenticationMethod(OWNER, NAME, again ? SecondOfTheServer : FirstOfTheServer);
				break;
			default:
				server.AddAuthorizationPolicy(OWNER, NAME, FirstPolicy).AddAuthorizationPolicy(OWNER, NAME, again ? SecondPolicy : FirstPolicy);
				break;
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		return provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems;
	}

	private static ISshClientAuthenticationMethod First(IServiceProvider provider) => throw new NotSupportedException();

	private static ISshClientAuthenticationMethod Second(IServiceProvider provider) => throw new NotSupportedException();

	private static ISshServerAuthenticationMethod FirstOfTheServer(IServiceProvider provider) => throw new NotSupportedException();

	private static ISshServerAuthenticationMethod SecondOfTheServer(IServiceProvider provider) => throw new NotSupportedException();

	private static ISshAuthorizationPolicy FirstPolicy(IServiceProvider provider) => throw new NotSupportedException();

	private static ISshAuthorizationPolicy SecondPolicy(IServiceProvider provider) => throw new NotSupportedException();
}
