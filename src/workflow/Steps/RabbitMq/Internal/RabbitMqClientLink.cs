// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using RabbitMQ.Client;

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
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A confirmed publish must not fail because its channel did not close.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "A confirmed publish must not fail because its channel did not close.")]
	public async Task PublishAsync(RabbitMqPublishRequestV1 request, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_publishTimeout);

		IChannel channel = await connection.CreateChannelAsync(_confirmed, timeout.Token).ConfigureAwait(false);
		try
		{
			BasicProperties properties = new()
			{
				MessageId = request.MessageId,
				ContentType = request.ContentType,
				Persistent = true,
				Headers = request.Headers?.ToDictionary(static header => header.Key, static header => (object?)header.Value, StringComparer.Ordinal),
			};
			await channel.BasicPublishAsync(
				request.Exchange, request.RoutingKey, mandatory: true, properties, Encoding.UTF8.GetBytes(request.Body), timeout.Token)
				.ConfigureAwait(false);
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
	public ValueTask DisposeAsync() => connection.DisposeAsync();
}
