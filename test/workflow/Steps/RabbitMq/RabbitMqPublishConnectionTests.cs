// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.RabbitMq.Internal;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>What the publish step reads from a connection, who may use it, and when it opens one.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RabbitMqPublishConnectionTests
{
	private static readonly RabbitMqPublishRequestV1 _request = new(RabbitMqStepsHost.NAME, "", "orders", "{}", "id-1");

	[Fact]
	public async Task PublishV1Async_WithTheDefaults_UsesTlsAndItsPort()
	{
		FakeRabbitMqBroker broker = new();
		await using ServiceProvider provider = Services(broker);

		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		RabbitMqConnectionSettings settings = Assert.Single(broker.Connections);
		Assert.Equal(
			("rabbit.example.test", 5671, "/", true, "alice", RabbitMqStepsHost.PASSWORD),
			(settings.Host, settings.Port, settings.VirtualHost, settings.Tls, settings.UserName, settings.Password));
	}

	[Fact]
	public async Task PublishV1Async_SettingsFromSecrets_AreRead()
	{
		FakeRabbitMqBroker broker = new();
		Dictionary<string, string?> settings = RabbitMqStepsHost.Connection(
			("Host", "secret:config:Secrets:Host"), ("Port", "5700"), ("VirtualHost", "shop"), ("Auth:Password", "secret:config:Secrets:Password"));
		settings["Secrets:Host"] = "inside.example.test";
		settings["Secrets:Password"] = "from the secret";
		await using ServiceProvider provider = Services(broker, settings);

		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		RabbitMqConnectionSettings read = Assert.Single(broker.Connections);
		Assert.Equal(("inside.example.test", 5700, "shop", "from the secret"), (read.Host, read.Port, read.VirtualHost, read.Password));
	}

	[Fact]
	public async Task PublishV1Async_PlaintextThatTheHostDoesNotAllow_FailsBeforeAnyConnection()
	{
		FakeRabbitMqBroker broker = new();
		await using ServiceProvider provider = Services(broker, RabbitMqStepsHost.Connection(("Tls", "false")));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.PublishAsync(_request)).ConfigureAwait(true);

		Assert.Contains("AllowPlaintext", failure.Message, StringComparison.Ordinal);
		Assert.Empty(broker.Connections);
	}

	[Fact]
	public async Task PublishV1Async_PlaintextThatTheHostAllows_UsesThePlainPort()
	{
		FakeRabbitMqBroker broker = new();
		await using ServiceProvider provider = RabbitMqStepsHost.Services(
			broker,
			static options =>
			{
				options.AllowedDestinations.Add("*");
				options.AllowPlaintext = true;
			},
			RabbitMqStepsHost.Connection(("Tls", "false")));

		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		RabbitMqConnectionSettings settings = Assert.Single(broker.Connections);
		Assert.Equal((false, 5672), (settings.Tls, settings.Port));
	}

	[Theory]
	[InlineData("Type", "ftp")]
	[InlineData("Host", null)]
	[InlineData("Auth:UserName", null)]
	[InlineData("Auth:Password", null)]
	[InlineData("Auth:Kind", "Bearer")]
	[InlineData("Tls", "maybe")]
	[InlineData("Port", "0")]
	[InlineData("Port", "amqp")]
	public async Task PublishV1Async_UnusableSetting_FailsBeforeAnyConnection(string key, string? value)
	{
		FakeRabbitMqBroker broker = new();
		await using ServiceProvider provider = Services(broker, RabbitMqStepsHost.Connection((key, value)));

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.PublishAsync(_request)).ConfigureAwait(true);

		Assert.Contains(RabbitMqStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Empty(broker.Connections);
	}

	// The connection names the steps that may use it; without a list, only the library's own names may, as the guard of its type says.
	[Theory]
	[InlineData(null, "RabbitMq/Publish", true)]
	[InlineData(null, "Http/Send", false)]
	[InlineData("Other/*", "RabbitMq/Publish", false)]
	[InlineData("RabbitMq/*", "RabbitMq/Publish", true)]
	public async Task PublishV1Async_StepTheConnectionDoesNotAdmit_FailsBeforeAnyConnection(string? allowed, string stepName, bool admitted)
	{
		FakeRabbitMqBroker broker = new();
		await using ServiceProvider provider = Services(
			broker, allowed is null ? RabbitMqStepsHost.Connection() : RabbitMqStepsHost.Connection(("AllowedSteps:0", allowed)));

		Exception? failure = await Record.ExceptionAsync(() => provider.GetRequiredService<IRabbitMqSteps>()
			.PublishV1Async(_request, RabbitMqStepsHost.Context(stepName), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal(admitted, failure is null);
		Assert.Equal(admitted ? 1 : 0, broker.Connections.Count);
	}

	[Fact]
	public async Task PublishV1Async_TwiceOnOneConnection_OpensItOnce()
	{
		FakeRabbitMqBroker broker = new();
		await using ServiceProvider provider = Services(broker);

		_ = await provider.PublishAsync(_request).ConfigureAwait(true);
		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		_ = Assert.Single(broker.Connections);
		Assert.Equal(2, broker.Published.Count);
	}

	[Fact]
	public async Task PublishV1Async_AfterTheConnectionIsLost_OpensANewOne()
	{
		FakeRabbitMqBroker broker = new();
		await using ServiceProvider provider = Services(broker);
		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		broker.Closed = true;
		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		Assert.Equal(2, broker.Connections.Count);
		Assert.Equal(1, broker.DisposedLinks);
	}

	// Another publish may still be on the replaced connection, so it closes only with the connector.
	[Fact]
	public async Task PublishV1Async_AfterTheSettingsChanged_OpensANewConnectionAndClosesTheOldOneLater()
	{
		FakeRabbitMqBroker broker = new();
		Dictionary<string, string?> settings = RabbitMqStepsHost.Connection(("Auth:Password", "secret:config:Secrets:Password"));
		settings["Secrets:Password"] = "first";
		await using ServiceProvider provider = Services(broker, settings);
		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		provider.GetRequiredService<IConfiguration>()["Secrets:Password"] = "second";
		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		Assert.Equal(["first", "second"], broker.Connections.Select(static opened => opened.Password));
		Assert.Equal(0, broker.DisposedLinks);
		await provider.DisposeAsync().ConfigureAwait(true);
		Assert.Equal(2, broker.DisposedLinks);
	}

	[Fact]
	public async Task PublishV1Async_AFailedConnection_IsTriedAgain()
	{
		FakeRabbitMqBroker broker = new() { ConnectFailure = new IOException("refused") };
		await using ServiceProvider provider = Services(broker);
		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.PublishAsync(_request)).ConfigureAwait(true);

		broker.ConnectFailure = null;
		_ = await provider.PublishAsync(_request).ConfigureAwait(true);

		Assert.Equal(2, broker.Connections.Count);
	}

	private static ServiceProvider Services(FakeRabbitMqBroker broker, Dictionary<string, string?>? settings = null)
		=> RabbitMqStepsHost.Services(broker, static options => options.AllowedDestinations.Add("*"), settings);
}
