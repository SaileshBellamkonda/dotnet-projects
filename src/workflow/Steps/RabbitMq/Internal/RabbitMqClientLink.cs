// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>A link over one connection of the RabbitMQ client.</summary>
/// <param name="connection">The open connection, which the link owns.</param>
/// <remarks>
/// Every publish has a channel of its own: a channel is not to be shared by concurrent publishes, and the broker closes the channel of a publish
/// it refuses, to an unknown exchange for example. The client does not recover the connection: the connector opens a new one instead.
/// </remarks>
internal sealed class RabbitMqClientLink(IConnection connection) : IRabbitMqLink
{
	private static readonly TimeSpan _publishTimeout = TimeSpan.FromSeconds(30);

	// Confirms that the client tracks: the publish returns when the broker acknowledged, and throws on a nack or a return
	private static readonly CreateChannelOptions _confirmed = new(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);

	/// <inheritdoc/>
	public bool IsOpen => connection.IsOpen;

	/// <summary>Opens a connection to the broker of the settings.</summary>
	/// <param name="settings">The settings.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link.</returns>
	/// <remarks>With TLS the certificate has to be trusted by the system and name the host.</remarks>
	public static async Task<IRabbitMqLink> OpenAsync(RabbitMqConnectionSettings settings, CancellationToken cancellationToken)
	{
		ConnectionFactory factory = new()
		{
			HostName = settings.Host,
			Port = settings.Port,
			VirtualHost = settings.VirtualHost,
			UserName = settings.UserName,
			Password = settings.Password,
			AutomaticRecoveryEnabled = false,
			TopologyRecoveryEnabled = false,
			ClientProvidedName = "GoldBull.Workflow",
		};
		if (settings.Tls)
		{
			factory.Ssl = new SslOption { Enabled = true, ServerName = settings.Host };
		}

		return new RabbitMqClientLink(await factory.CreateConnectionAsync(cancellationToken).ConfigureAwait(false));
	}

	/// <inheritdoc/>
	public Task PublishAsync(RabbitMqPublishRequestV1 request, CancellationToken cancellationToken)
	{
		BasicProperties properties = new()
		{
			MessageId = request.MessageId,
			ContentType = request.ContentType,
			Persistent = true,
			Headers = request.Headers?.ToDictionary(static header => header.Key, static header => (object?)header.Value, StringComparer.Ordinal),
		};
		return PublishAsync(request.Exchange, request.RoutingKey, properties, Encoding.UTF8.GetBytes(request.Body), cancellationToken);
	}

	/// <inheritdoc/>
	public Task DeadLetterAsync(string queue, RabbitMqDelivery delivery, string reason, CancellationToken cancellationToken)
		=> PublishAsync(string.Empty, queue, delivery.DeadLetterProperties(reason), delivery.Message.Body, cancellationToken);

	/// <inheritdoc/>
	public async Task<IRabbitMqSubscription> SubscribeAsync(
		string queue, ushort prefetch, Func<IRabbitMqSubscription, RabbitMqDelivery, Task> handle, CancellationToken cancellationToken)
	{
		IChannel channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
		RabbitMqClientSubscription subscription = new(channel);
		try
		{
			await channel.BasicQosAsync(prefetchSize: 0, prefetch, global: false, cancellationToken).ConfigureAwait(false);
			AsyncEventingBasicConsumer consumer = new(channel);
			// The handling is not awaited: the dispatcher of the client has to stay free for the cancel of the broker while deliveries are held.
			// The prefetch bounds how many run. The body is copied before this returns, while the buffer of the client still holds it.
			consumer.ReceivedAsync += (_, delivered) =>
			{
				_ = handle(subscription, RabbitMqDelivery.From(delivered.DeliveryTag, delivered.RoutingKey, delivered.BasicProperties, delivered.Body));
				return Task.CompletedTask;
			};
			// A closed channel, also by a lost connection, and a cancel by the broker: a deleted queue or the acknowledgement timeout.
			channel.ChannelShutdownAsync += (_, shutdown) =>
			{
				subscription.Close($"{shutdown.ReplyCode} {shutdown.ReplyText}");
				return Task.CompletedTask;
			};
			consumer.UnregisteredAsync += (_, _) =>
			{
				subscription.Close("the broker cancelled the consumer");
				return Task.CompletedTask;
			};
			_ = await channel.BasicConsumeAsync(queue, autoAck: false, consumer, cancellationToken).ConfigureAwait(false);
			return subscription;
		}
		catch
		{
			await subscription.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	// A channel of its own, confirms and mandatory: returns only when the broker took and routed the message
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A confirmed publish must not fail because its channel did not close.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "A confirmed publish must not fail because its channel did not close.")]
	private async Task PublishAsync(
		string exchange, string routingKey, BasicProperties properties, ReadOnlyMemory<byte> body, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_publishTimeout);

		IChannel channel = await connection.CreateChannelAsync(_confirmed, timeout.Token).ConfigureAwait(false);
		try
		{
			await channel.BasicPublishAsync(exchange, routingKey, mandatory: true, properties, body, timeout.Token).ConfigureAwait(false);
		}
		finally
		{
			try
			{
				await channel.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception)
			{
				// The outcome of the publish stands.
			}
		}
	}

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A connection that is given up may fail to close.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "A connection that is given up may fail to close.")]
	public async ValueTask DisposeAsync()
	{
		try
		{
			await connection.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// A lost connection has nothing left to close.
		}
	}
}
