// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent;

/// <summary>The announcement of agent forwarding where one container holds a client and a server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AnnouncementTests
{
	[Theory]
	[InlineData(true, true, true)]
	[InlineData(true, true, false)]
	[InlineData(true, false, true)]
	[InlineData(false, true, true)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	[Trait("Case", "TC-FEAT-055")]
	public void Announcement_BelongsToTheSideThatTurnedItOn(bool clientFirst, bool onTheClient, bool onTheServer)
	{
		ServiceCollection services = new();
		Action[] sides =
		[
			() =>
			{
				ISshClientBuilder client = services.AddSshClient();

				if (onTheClient)
				{
					client.ConfigureForwarding(static forwarding => forwarding.AddAgentForwarding("tests"));
				}
			},
			() =>
			{
				ISshServerBuilder server = services.AddSshServer();

				if (onTheServer)
				{
					server.ConfigureForwarding(static forwarding => forwarding.AddAgentForwarding("tests"));
				}
			},
		];

		foreach (Action side in clientFirst ? sides : [sides[1], sides[0]])
		{
			side();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Empty(provider.GetRequiredService<ISshFeatureCatalog>().OpenProblems);
		Assert.Equal(0, Announced(provider, SshBuilderRole.Client));
		Assert.Equal(onTheServer ? 1 : 0, Announced(provider, SshBuilderRole.Server));
	}

	private static int Announced(ServiceProvider provider, SshBuilderRole role) =>
		provider.GetSshHandlers<ISshExtension>(null, role).Count(static extension => extension.Name == "agent-forward");
}
