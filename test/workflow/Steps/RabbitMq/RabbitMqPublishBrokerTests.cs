// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

using RabbitMQ.Client;

namespace GoldBull.Workflow.Steps.RabbitMq;

/// <summary>The publish step against a real broker.</summary>
/// <param name="server">The broker.</param>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Docker")]
public sealed class RabbitMqPublishBrokerTests(RabbitMqBrokerFixture server) : IClassFixture<RabbitMqBrokerFixture>
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task PublishV1Async_ToAnExistingQueue_PutsTheMessageThereWithItsId()
	{
		Uri address = server.RequireAddress();
		ConnectionFactory factory = new() { Uri = address };
		IConnection connection = await factory.CreateConnectionAsync(Token).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable connectionLifetime = connection.ConfigureAwait(true);
		IChannel channel = await connection.CreateChannelAsync(cancellationToken: Token).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable channelLifetime = channel.ConfigureAwait(true);
		string queue = Guid.NewGuid().ToString("N");
		_ = await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: Token).ConfigureAwait(true);
		await using ServiceProvider provider = Services(address, server.Password);

		_ = await provider.PublishAsync(
			new RabbitMqPublishRequestV1(RabbitMqStepsHost.NAME, "", queue, "{\"order\":1}", "id-1", "application/json")).ConfigureAwait(true);

		BasicGetResult? message = await channel.BasicGetAsync(queue, autoAck: true, Token).ConfigureAwait(true);
		Assert.NotNull(message);
		Assert.Equal("id-1", message.BasicProperties.MessageId);
		Assert.Equal("application/json", message.BasicProperties.ContentType);
		Assert.Equal("{\"order\":1}", Encoding.UTF8.GetString(message.Body.Span));
	}

	[Fact]
	public async Task PublishV1Async_ThatNoQueueTakes_FailsNamingTheConnection()
	{
		Uri address = server.RequireAddress();
		await using ServiceProvider provider = Services(address, server.Password);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.PublishAsync(Message(exchange: "", "no-such-queue"))).ConfigureAwait(true);

		Assert.Contains(RabbitMqStepsHost.NAME, failure.Message, StringComparison.Ordinal);
		Assert.Contains("route", failure.Message, StringComparison.Ordinal);
	}

	// A full queue with the overflow behaviour reject-publish makes the broker answer with a negative acknowledgement.
	[Fact]
	public async Task PublishV1Async_ThatTheBrokerDoesNotAccept_Fails()
	{
		Uri address = server.RequireAddress();
		ConnectionFactory factory = new() { Uri = address };
		IConnection connection = await factory.CreateConnectionAsync(Token).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable connectionLifetime = connection.ConfigureAwait(true);
		IChannel channel = await connection.CreateChannelAsync(cancellationToken: Token).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable channelLifetime = channel.ConfigureAwait(true);
		string queue = Guid.NewGuid().ToString("N");
		Dictionary<string, object?> full = new() { ["x-max-length"] = 1, ["x-overflow"] = "reject-publish" };
		_ = await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, full, cancellationToken: Token).ConfigureAwait(true);
		await using ServiceProvider provider = Services(address, server.Password);
		_ = await provider.PublishAsync(Message(exchange: "", queue)).ConfigureAwait(true);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.PublishAsync(Message(exchange: "", queue))).ConfigureAwait(true);

		Assert.Contains("did not accept", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1u, await channel.MessageCountAsync(queue, Token).ConfigureAwait(true));
	}

	// The broker closes the channel for an unknown exchange; the shared connection stays usable.
	[Fact]
	public async Task PublishV1Async_ToAnUnknownExchange_FailsAndTheNextPublishWorks()
	{
		Uri address = server.RequireAddress();
		ConnectionFactory factory = new() { Uri = address };
		IConnection connection = await factory.CreateConnectionAsync(Token).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable connectionLifetime = connection.ConfigureAwait(true);
		IChannel channel = await connection.CreateChannelAsync(cancellationToken: Token).ConfigureAwait(true);
		await using ConfiguredAsyncDisposable channelLifetime = channel.ConfigureAwait(true);
		string queue = Guid.NewGuid().ToString("N");
		_ = await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: Token).ConfigureAwait(true);
		await using ServiceProvider provider = Services(address, server.Password);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.PublishAsync(Message("no-such-exchange", "key"))).ConfigureAwait(true);
		_ = await provider.PublishAsync(Message(exchange: "", queue)).ConfigureAwait(true);

		Assert.Contains("no-such-exchange", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1u, await channel.MessageCountAsync(queue, Token).ConfigureAwait(true));
	}

	[Fact]
	public async Task PublishV1Async_WithAWrongPassword_SaysThatTheSignInWasRefused()
	{
		const string WRONG = "zq9-wrong-password";
		await using ServiceProvider provider = Services(server.RequireAddress(), WRONG);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.PublishAsync(Message(exchange: "", "orders"))).ConfigureAwait(true);

		Assert.Contains("sign-in", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(WRONG, failure.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true, ConnectionFailureReason.None)]
	[InlineData(false, ConnectionFailureReason.Unauthorized)]
	public async Task TestAsync_AgainstTheBroker_SaysWhetherTheConnectionSignsIn(bool rightPassword, ConnectionFailureReason reason)
	{
		await using ServiceProvider provider = Services(server.RequireAddress(), rightPassword ? server.Password : "zq9-wrong-password");
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "rabbitmq");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>().GetAsync(RabbitMqStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.Equal((rightPassword, reason), (result.Succeeded, result.Reason));
	}

	private static RabbitMqPublishRequestV1 Message(string exchange, string routingKey) => new(RabbitMqStepsHost.NAME, exchange, routingKey, "{}", "id-1");

	private static ServiceProvider Services(Uri address, string password) => RabbitMqStepsHost.Services(
		broker: null,
		static options =>
		{
			options.AllowedDestinations.Add("*");
			options.AllowPlaintext = true;
		},
		RabbitMqStepsHost.Connection(
			("Host", address.Host),
			("Port", address.Port.ToString(CultureInfo.InvariantCulture)),
			("Tls", "false"),
			("Auth:UserName", RabbitMqBrokerFixture.USER),
			("Auth:Password", password)));
}
