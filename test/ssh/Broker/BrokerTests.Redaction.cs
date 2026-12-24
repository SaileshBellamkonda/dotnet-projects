// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Broker.Doubles;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Broker;

// What the broker and its own client store of a command line.
public sealed partial class BrokerTests
{
	// The redactor registered on the builder of the broker's client serves the broker's audit and the client's.
	[Theory]
	[InlineData(false, "echo ***")]
	[InlineData(true, "[command not recorded]")]
	[Trait("Case", "TC-AUDIT-041")]
	public async Task CommandThroughTheBroker_IsStoredAsTheRedactorGivesIt(bool fails, string stored)
	{
		BrokerServer server = await StartServerAsync();
		RecordingSink sink = new();
		ServiceCollection services = new();
		services.AddSingleton<ISshBrokerTargetResolver>(_resolver);
		ISshClientBuilder own = services.AddSshBroker(options =>
		{
			options.Enabled = true;
			options.Endpoint = _endpoint;
			options.AllowElevated = Environment.IsPrivilegedProcess;
		});
		own.ConfigureTransport(transport => transport.UseCarrierConnector(BrokerServer.OWNER, server));
		own.ConfigureGovernance(governance => governance.AddAuditSink(BrokerServer.OWNER, "test", sink));
		own.UseCommandRedactor(BrokerServer.OWNER, new Redactor(fails));
		await using ServiceProvider provider = services.BuildServiceProvider();
		await provider.GetRequiredService<SshBroker>().StartAsync(Token);
		SshBrokerClient client = provider.GetRequiredService<SshBrokerClient>();

		Assert.Equal("s3cr3t\n", await RunAsync(Own(await client.ConnectAsync(Target(), Token)), "echo s3cr3t"));

		// One event of the broker and one of its client.
		SshAuditEvent[] commands = [.. sink.Events.Where(static item => item.Type == SshAuditEventTypes.COMMAND)];
		Assert.Equal(2, commands.Length);
		Assert.All(commands, item => Assert.Equal(stored, item.Target));
	}

	private sealed class Redactor(bool fails) : ISshCommandRedactor
	{
		public string Redact(string command) =>
			fails ? throw new InvalidOperationException("The redactor fails on " + command) : command.Replace("s3cr3t", "***", StringComparison.Ordinal);
	}
}
