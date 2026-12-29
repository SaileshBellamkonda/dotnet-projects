// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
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
	public async Task PublishAsync_ToAnExistingQueue_PutsTheMessageThereWithItsId()
	{
		Uri address = server.RequireAddress();
		ConnectionFactory factory = new() { Uri = address };
		using IConnection connection = await factory.CreateConnectionAsync(Token).ConfigureAwait(true);
		using IChannel channel = await connection.CreateChannelAsync(cancellationToken: Token).ConfigureAwait(true);
		string queue = Guid.NewGuid().ToString("N");
		_ = await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: Token).ConfigureAwait(true);
		using ServiceProvider provider = RabbitMqStepsHost.Services(
			broker: null,
			options => options.AllowedDestinations.Add($"/{queue}"),
			RabbitMqStepsHost.Connection(
				("Host", address.Host),
				("Port", address.Port.ToString(CultureInfo.InvariantCulture)),
				("Tls", "false"),
				("Auth:UserName", RabbitMqBrokerFixture.USER),
				("Auth:Password", server.Password)));

		_ = await provider.Steps().PublishAsync(
			new RabbitMqPublishRequestV1(RabbitMqStepsHost.NAME, "", queue, "{\"order\":1}", "id-1", "application/json"),
			cancellationToken: Token).ConfigureAwait(true);

		BasicGetResult? message = await channel.BasicGetAsync(queue, autoAck: true, Token).ConfigureAwait(true);
		Assert.NotNull(message);
		Assert.Equal("id-1", message.BasicProperties.MessageId);
		Assert.Equal("application/json", message.BasicProperties.ContentType);
		Assert.Equal("{\"order\":1}", Encoding.UTF8.GetString(message.Body.Span));
	}
}
