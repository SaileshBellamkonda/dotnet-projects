// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using Confluent.Kafka;

namespace GoldBull.Workflow.Steps.Kafka.Internal;

/// <summary>A link over one idempotent producer, which waits for every in-sync replica.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class KafkaClientLink : IKafkaLink
{
	/// <summary>The header that carries the id of a message.</summary>
	public const string MESSAGE_ID_HEADER = "goldbull-message-id";

	// How long the client keeps trying to have a record persisted; its own default is five minutes
	private static readonly TimeSpan _messageTimeout = TimeSpan.FromSeconds(30);

	private static readonly TimeSpan _metadataTimeout = TimeSpan.FromSeconds(10);

	private readonly IProducer<byte[]?, byte[]?> _producer;

	// Why the client cannot reach or sign in to the cluster: a delivery or a metadata request says only that it ran out of time
	private Error? _connectionError;

	private volatile bool _fatal;

	private KafkaClientLink(KafkaConnectionSettings settings)
	{
		// Without a log handler the native library writes to standard error, past the logging of the host and its redaction
		_producer = new ProducerBuilder<byte[]?, byte[]?>(Configure(settings))
			.SetLogHandler(static (_, _) => { })
			.SetErrorHandler((_, error) => Record(error))
			.Build();
	}

	/// <inheritdoc/>
	public bool IsOpen => !_fatal;

	/// <summary>Gives the settings that a producer and a consumer of a connection share.</summary>
	/// <param name="settings">The settings.</param>
	/// <returns>The configuration.</returns>
	public static ClientConfig Client(KafkaConnectionSettings settings) => new()
	{
		BootstrapServers = settings.BootstrapServers,
		SecurityProtocol = settings.SecurityProtocol,
		SaslMechanism = settings.SaslMechanism,
		SaslUsername = settings.User,
		SaslPassword = settings.Password,
	};

	/// <summary>Gives the configuration of the producer of a connection.</summary>
	/// <param name="settings">The settings.</param>
	/// <returns>The configuration: a record counts as produced when every in-sync replica has it, and a retry writes it once.</returns>
	public static ProducerConfig Configure(KafkaConnectionSettings settings) => new(Client(settings))
	{
		Acks = Acks.All,
		EnableIdempotence = true,
		MessageTimeoutMs = (int)_messageTimeout.TotalMilliseconds,
	};

	/// <summary>Makes a producer for the settings. It connects in the background.</summary>
	/// <param name="settings">The settings.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the link and disposes it.")]
	public static Task<IKafkaLink> OpenAsync(KafkaConnectionSettings settings, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return Task.FromResult<IKafkaLink>(new KafkaClientLink(settings));
	}

	/// <inheritdoc/>
	public async Task<KafkaProduceResultV1> ProduceAsync(KafkaProduceRequestV1 request, CancellationToken cancellationToken)
	{
		Headers headers = [];
		foreach ((string name, string value) in request.Headers ?? new Dictionary<string, string>())
		{
			if (!string.Equals(name, MESSAGE_ID_HEADER, StringComparison.Ordinal))
			{
				headers.Add(name, Encoding.UTF8.GetBytes(value));
			}
		}

		headers.Add(MESSAGE_ID_HEADER, Encoding.UTF8.GetBytes(request.MessageId));
		Message<byte[]?, byte[]?> message = new()
		{
			Key = request.Key is null ? null : Encoding.UTF8.GetBytes(request.Key),
			Value = Encoding.UTF8.GetBytes(request.Value),
			Headers = headers,
		};

		DeliveryResult<byte[]?, byte[]?> delivery = await DeliverAsync(request.Topic, message, cancellationToken).ConfigureAwait(false);
		return new KafkaProduceResultV1(delivery.Topic, delivery.Partition.Value, delivery.Offset.Value, request.MessageId);
	}

	/// <inheritdoc/>
	public Task ForwardAsync(string topic, KafkaRecord record, CancellationToken cancellationToken)
	{
		Headers headers = [];
		foreach ((string name, byte[]? value) in record.Headers)
		{
			headers.Add(name, value);
		}

		return DeliverAsync(topic, new Message<byte[]?, byte[]?> { Key = record.Key, Value = record.Value, Headers = headers }, cancellationToken);
	}

	/// <inheritdoc/>
	public Task ProbeAsync(CancellationToken cancellationToken) => Task.Run(
		() =>
		{
			using IAdminClient admin = new DependentAdminClientBuilder(_producer.Handle).Build();
			try
			{
				_ = admin.GetMetadata(_metadataTimeout);
			}
			catch (KafkaException) when (_connectionError is { } cause)
			{
				throw new KafkaException(cause);
			}
		},
		cancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		// A producer that is disposed with records under way never answers for them
		_ = await Task.Run(() => _producer.Flush(_messageTimeout)).ConfigureAwait(false);
		_producer.Dispose();
	}

	// Succeeds only when the record is persisted
	private async Task<DeliveryResult<byte[]?, byte[]?>> DeliverAsync(
		string topic, Message<byte[]?, byte[]?> message, CancellationToken cancellationToken)
	{
		try
		{
			DeliveryResult<byte[]?, byte[]?> delivery = await _producer.ProduceAsync(topic, message, cancellationToken).ConfigureAwait(false);
			if (delivery.Status != PersistenceStatus.Persisted)
			{
				throw new InvalidOperationException($"The cluster did not confirm that the record is persisted: {delivery.Status}.");
			}

			_ = Interlocked.Exchange(ref _connectionError, null);
			return delivery;
		}
		catch (ProduceException<byte[]?, byte[]?> exception) when (exception.Error.Code == ErrorCode.Local_MsgTimedOut && _connectionError is { } cause)
		{
			throw new KafkaException(cause);
		}
	}

	// A refused sign-in explains more than the lost connection that follows it, so it is kept
	private void Record(Error error)
	{
		if (error.IsFatal)
		{
			_fatal = true;
		}

		if (error.Code is ErrorCode.Local_Authentication
			|| _connectionError?.Code != ErrorCode.Local_Authentication)
		{
			_connectionError = error;
		}
	}
}
