// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Azure.Messaging.ServiceBus;

namespace GoldBull.Workflow.Steps.ServiceBus.Internal;

/// <summary>A link over one <see cref="ServiceBusClient"/>, which keeps a sender for each queue and topic.</summary>
/// <param name="client">The client, which the link owns.</param>
/// <param name="entity">The queue or topic that the connection string is limited to, or <see langword="null"/>.</param>
internal sealed class ServiceBusClientLink(ServiceBusClient client, string? entity) : IServiceBusLink
{
	// A queue that does not exist: that the service says so shows that it was reached and took the sign-in
	private const string PROBE_ENTITY = "goldbull-connection-test";

	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

	private readonly ConcurrentDictionary<string, ServiceBusSender> _senders = new(StringComparer.OrdinalIgnoreCase);

	/// <inheritdoc/>
	public bool IsOpen => !client.IsClosed;

	/// <summary>Makes a client for the settings. Nothing is sent to the service until the link is used.</summary>
	/// <param name="settings">The settings.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the link.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The link owns the client and disposes it.")]
	public static Task<IServiceBusLink> OpenAsync(ServiceBusConnectionSettings settings, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ServiceBusClientOptions options = new() { RetryOptions = new ServiceBusRetryOptions { TryTimeout = TimeSpan.FromSeconds(10) } };
		string? entity = settings.ConnectionString is null ? null : ServiceBusConnectionStringProperties.Parse(settings.ConnectionString).EntityPath;
		ServiceBusClient client = settings.ConnectionString is { } connectionString
			? new ServiceBusClient(connectionString, options)
			: new ServiceBusClient(settings.Namespace, settings.Credential, options);
		return Task.FromResult<IServiceBusLink>(new ServiceBusClientLink(client, entity));
	}

	/// <inheritdoc/>
	public async Task SendAsync(ServiceBusSendRequestV1 request, CancellationToken cancellationToken)
	{
		ServiceBusMessage message = new(request.Body)
		{
			MessageId = request.MessageId,
			ContentType = request.ContentType,
			Subject = request.Subject,
		};
		if (!string.IsNullOrEmpty(request.SessionId))
		{
			message.SessionId = request.SessionId;
		}

		if (request.ScheduledTime is { } scheduled)
		{
			message.ScheduledEnqueueTime = scheduled;
		}

		foreach ((string key, string value) in request.Properties ?? new Dictionary<string, string>())
		{
			message.ApplicationProperties[key] = value;
		}

		ServiceBusSender sender = _senders.GetOrAdd(request.Destination, client.CreateSender);
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeout.CancelAfter(_timeout);
		await sender.SendMessageAsync(message, timeout.Token).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task ProbeAsync(CancellationToken cancellationToken)
	{
		ServiceBusSender sender = client.CreateSender(entity ?? PROBE_ENTITY);
		await using ConfiguredAsyncDisposable disposal = sender.ConfigureAwait(false);
		try
		{
			// Opens the link to the queue without sending anything
			using ServiceBusMessageBatch batch = await sender.CreateMessageBatchAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (ServiceBusException exception) when (exception.Reason == ServiceBusFailureReason.MessagingEntityNotFound && entity is null)
		{
			// The expected answer
		}
	}

	/// <inheritdoc/>
	public async Task CheckSourceAsync(ServiceBusSource source, CancellationToken cancellationToken)
	{
		// The service gives out a session of a source that requires sessions, also one that holds no message, and refuses every other source.
		// Unlike a receive, asking this way takes no message
		string session = $"{PROBE_ENTITY}-{Guid.NewGuid():N}";
		try
		{
			ServiceBusSessionReceiver receiver = source.Queue.Length > 0
				? await client.AcceptSessionAsync(source.Queue, session, cancellationToken: cancellationToken).ConfigureAwait(false)
				: await client.AcceptSessionAsync(source.Topic, source.Subscription, session, cancellationToken: cancellationToken).ConfigureAwait(false);
			await receiver.DisposeAsync().ConfigureAwait(false);
		}
		catch (InvalidOperationException exception) when (exception.Message.Contains("session", StringComparison.OrdinalIgnoreCase))
		{
			return;
		}

		throw new ServiceBusSessionRequiredException($"'{source}' requires sessions.");
	}

	/// <inheritdoc/>
	public Task<IServiceBusSubscription> SubscribeAsync(
		ServiceBusSource source, int maxConcurrentCalls, TimeSpan maxLockRenewal, Func<ServiceBusDelivery, Task> handle,
		Func<Exception, Task> report, CancellationToken cancellationToken)
	{
		ServiceBusProcessorOptions options = new()
		{
			AutoCompleteMessages = false,
			ReceiveMode = ServiceBusReceiveMode.PeekLock,
			MaxConcurrentCalls = maxConcurrentCalls,
			// A message that is fetched ahead is locked while nothing renews its lock
			PrefetchCount = 0,
			MaxAutoLockRenewalDuration = maxLockRenewal,
		};
		ServiceBusProcessor processor = source.Queue.Length > 0
			? client.CreateProcessor(source.Queue, options)
			: client.CreateProcessor(source.Topic, source.Subscription, options);
		return ServiceBusClientSubscription.StartAsync(processor, handle, report, cancellationToken);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => client.DisposeAsync();
}
