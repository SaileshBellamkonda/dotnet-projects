// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 section 7.

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>A client and a server of one name keep the forwarding registered for them apart.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingSideTests
{
	private const string OWNER = "side-tests";

	// A jump host is both. What its server forwards for those who log in to it is not for the servers it connects to,
	// and a policy written for one side never decides for the other.
	[Theory]
	[InlineData(null, true)]
	[InlineData(null, false)]
	[InlineData("edge", true)]
	[InlineData("edge", false)]
	[Trait("Case", "TC-FEAT-046")]
	public async Task ForwardingAddedForOneSide_IsNotThatOfTheOther(string? name, bool onClient)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient(name);
		ISshServerBuilder server = services.AddSshServer(name);
		ISshFeatureBuilder added = onClient ? client : server;
		added.ConfigureForwarding(scope =>
		{
			scope.AddTcpForwarding(OWNER);
			scope.AddForwardingPolicy(OWNER, "mine", new RulePolicy(static _ => true));
		});
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshBuilderRole side = onClient ? SshBuilderRole.Client : SshBuilderRole.Server;
		SshBuilderRole other = onClient ? SshBuilderRole.Server : SshBuilderRole.Client;

		Assert.Single(provider.GetSshHandlers<ISshForwardingProtocol>(name, side));
		Assert.Single(provider.GetSshHandlers<ISshForwardingConnector>(name, side));
		Assert.Single(provider.GetSshHandlers<ISshForwardingListenerFactory>(name, side));
		Assert.Equal(2, provider.GetSshHandlers<ISshForwardingPolicy>(name, side).Count());
		Assert.Empty(provider.GetSshHandlers<ISshForwardingProtocol>(name, other));
		Assert.Empty(provider.GetSshHandlers<ISshForwardingConnector>(name, other));
		Assert.Empty(provider.GetSshHandlers<ISshForwardingListenerFactory>(name, other));
		Assert.Empty(provider.GetSshHandlers<ISshForwardingPolicy>(name, other));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("edge")]
	[Trait("Case", "TC-FEAT-046")]
	public async Task ProtocolRemovedFromOneSide_TakesOnlyWhatServedItThere(string? name)
	{
		ServiceCollection services = new();
		ISshClientBuilder client = services.AddSshClient(name);
		ISshServerBuilder server = services.AddSshServer(name);
		client.ConfigureForwarding(static scope => scope.AddTcpForwarding(OWNER));
		server.ConfigureForwarding(static scope => scope.AddTcpForwarding(OWNER));

		using ECDsa algorithm = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey hostKey = new(algorithm);
		server.AddHostKey(OWNER, "test", hostKey);

		client.ConfigureForwarding(static scope => scope.RemoveForwardingProtocol(OWNER, SshTcpForwardingProtocol.PROTOCOL_NAME));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// The connector the server alone still has the protocol of is no fault of the set-up.
		provider.GetRequiredService<IStartupValidator>().Validate();

		Assert.Empty(provider.GetSshHandlers<ISshForwardingProtocol>(name, SshBuilderRole.Client));
		Assert.Empty(provider.GetSshHandlers<ISshForwardingConnector>(name, SshBuilderRole.Client));
		Assert.Empty(provider.GetSshHandlers<ISshForwardingListenerFactory>(name, SshBuilderRole.Client));
		Assert.Single(provider.GetSshHandlers<ISshForwardingProtocol>(name, SshBuilderRole.Server));
		Assert.Single(provider.GetSshHandlers<ISshForwardingConnector>(name, SshBuilderRole.Server));
		Assert.Single(provider.GetSshHandlers<ISshForwardingListenerFactory>(name, SshBuilderRole.Server));
	}
}
