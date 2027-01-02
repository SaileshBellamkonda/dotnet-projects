// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using System.Globalization;
using System.Text;

using Amazon;
using Amazon.Runtime;
using Amazon.Runtime.Endpoints;
using Amazon.SQS;
using Amazon.SQS.Model;

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>A client of one connection over the AWS SDK.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SqsClientLink : ISqsLink
{
	/// <summary>The message attribute that carries the id of a message.</summary>
	public const string MESSAGE_ID_ATTRIBUTE = "goldbull-message-id";

	/// <summary>The message attribute that says why a message was dead lettered.</summary>
	public const string REASON_ATTRIBUTE = "goldbull-dead-letter-reason";

	// The most message attributes the service takes
	private const int MAX_ATTRIBUTES = 10;

	private const string GROUP_ATTRIBUTE = "MessageGroupId";
	private const string TEXT = "String";
	private const string SENT_ATTRIBUTE = "SentTimestamp";

	// The longest the service waits for a message
	private const int WAIT_SECONDS = 20;

	// Longer than the longest wait of a receive
	private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(60);

	private readonly AmazonSQSClient _client;
	private readonly Uri _endpoint;

	/// <summary>Initializes a new instance of the <see cref="SqsClientLink"/> class.</summary>
	/// <param name="settings">Where the service is and how to sign in.</param>
	public SqsClientLink(SqsConnectionSettings settings)
	{
		// A redirect would send a signed request to a host that the connection does not name
		AmazonSQSConfig config = new() { Timeout = _requestTimeout, AllowAutoRedirect = false };
		if (settings.ServiceUrl is null)
		{
			config.RegionEndpoint = RegionEndpoint.GetBySystemName(settings.Region);
		}
		else
		{
			config.ServiceURL = settings.ServiceUrl;
			config.AuthenticationRegion = settings.Region;
		}

		_endpoint = new Uri(settings.ServiceUrl ?? config.DetermineServiceOperationEndpoint(new ServiceOperationEndpointParameters(new ListQueuesRequest())).URL);
		_client = settings.AccessKeyId is null
			? new AmazonSQSClient(config)
			: new AmazonSQSClient(new BasicAWSCredentials(settings.AccessKeyId, settings.SecretAccessKey), config);
	}

	/// <inheritdoc/>
	public async Task<SqsSendResultV1> SendAsync(SqsSendRequestV1 request, CancellationToken cancellationToken)
	{
		string queueUrl = await GetQueueUrlAsync(request.Queue, cancellationToken).ConfigureAwait(false);
		Dictionary<string, MessageAttributeValue> attributes = new(StringComparer.Ordinal);
		foreach ((string name, string value) in request.Attributes ?? new Dictionary<string, string>())
		{
			attributes[name] = new MessageAttributeValue { DataType = TEXT, StringValue = value };
		}

		attributes[MESSAGE_ID_ATTRIBUTE] = new MessageAttributeValue { DataType = TEXT, StringValue = request.MessageId };
		SendMessageRequest send = new()
		{
			QueueUrl = queueUrl,
			MessageBody = request.Body,
			MessageAttributes = attributes,
			MessageGroupId = request.GroupId,
		};
		if (request.Queue.EndsWith(SqsQueueNames.FIFO_SUFFIX, StringComparison.Ordinal))
		{
			send.MessageDeduplicationId = request.MessageId;
		}
		else if (request.Delay is { } delay)
		{
			send.DelaySeconds = (int)Math.Ceiling(delay.TotalSeconds);
		}

		SendMessageResponse response = await _client.SendMessageAsync(send, cancellationToken).ConfigureAwait(false);
		return string.IsNullOrEmpty(response.MessageId)
			? throw new InvalidOperationException("The service returned no message id, so the message is not known to be stored.")
			: new SqsSendResultV1(request.Queue, request.MessageId, response.MessageId, response.SequenceNumber);
	}

	/// <inheritdoc/>
	public async Task ProbeAsync(CancellationToken cancellationToken)
		=> _ = await _client.ListQueuesAsync(new ListQueuesRequest { MaxResults = 1 }, cancellationToken).ConfigureAwait(false);

	/// <inheritdoc/>
	public async Task<IReadOnlyList<SqsDelivery>> ReceiveAsync(
		string queueUrl, int count, TimeSpan visibility, CancellationToken cancellationToken)
	{
		ReceiveMessageResponse response = await _client.ReceiveMessageAsync(
			new ReceiveMessageRequest
			{
				QueueUrl = queueUrl,
				MaxNumberOfMessages = count,
				WaitTimeSeconds = WAIT_SECONDS,
				VisibilityTimeout = (int)visibility.TotalSeconds,
				MessageAttributeNames = ["All"],
				MessageSystemAttributeNames = [SENT_ATTRIBUTE, GROUP_ATTRIBUTE],
			},
			cancellationToken).ConfigureAwait(false);
		return [.. (response.Messages ?? []).Select(Read)];
	}

	/// <inheritdoc/>
	public async Task ChangeVisibilityAsync(string queueUrl, string receiptHandle, TimeSpan visibility, CancellationToken cancellationToken)
		=> _ = await _client.ChangeMessageVisibilityAsync(queueUrl, receiptHandle, (int)visibility.TotalSeconds, cancellationToken).ConfigureAwait(false);

	/// <inheritdoc/>
	public async Task DeleteAsync(string queueUrl, string receiptHandle, CancellationToken cancellationToken)
		=> _ = await _client.DeleteMessageAsync(queueUrl, receiptHandle, cancellationToken).ConfigureAwait(false);

	/// <inheritdoc/>
	public async Task DeadLetterAsync(string queueUrl, SqsDelivery delivery, string reason, CancellationToken cancellationToken)
	{
		Dictionary<string, MessageAttributeValue> attributes = new(delivery.Attributes, StringComparer.Ordinal);

		// A message that already has the most attributes is sent as it is: one more and the queue would refuse it every time
		if (attributes.Count < MAX_ATTRIBUTES || attributes.ContainsKey(REASON_ATTRIBUTE))
		{
			attributes[REASON_ATTRIBUTE] = new MessageAttributeValue { DataType = TEXT, StringValue = reason };
		}

		SendMessageRequest send = new() { QueueUrl = queueUrl, MessageBody = delivery.Body, MessageAttributes = attributes };
		if (queueUrl.EndsWith(SqsQueueNames.FIFO_SUFFIX, StringComparison.Ordinal))
		{
			// The id of the received message, so that a dead letter that is sent again is stored once
			send.MessageGroupId = delivery.GroupId;
			send.MessageDeduplicationId = delivery.ServiceMessageId;
		}

		SendMessageResponse response = await _client.SendMessageAsync(send, cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrEmpty(response.MessageId))
		{
			throw new InvalidOperationException("The service returned no message id, so the dead letter is not known to be stored.");
		}
	}

	/// <inheritdoc/>
	public void Dispose() => _client.Dispose();

	// An attribute of a binary type has no text, so it is no header
	private static SqsDelivery Read(Message received)
	{
		Dictionary<string, string> headers = new(StringComparer.Ordinal);
		foreach ((string name, MessageAttributeValue value) in received.MessageAttributes ?? [])
		{
			if (value.StringValue is { } text)
			{
				headers[name] = text;
			}
		}

		string? messageId = headers.GetValueOrDefault(MESSAGE_ID_ATTRIBUTE);
		DateTimeOffset? sentAt = received.Attributes?.GetValueOrDefault(SENT_ATTRIBUTE) is { } sent
			&& long.TryParse(sent, NumberStyles.None, CultureInfo.InvariantCulture, out long milliseconds)
				? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds)
				: null;
		return new SqsDelivery
		{
			ReceiptHandle = received.ReceiptHandle,
			ServiceMessageId = received.MessageId,
			Body = received.Body ?? "",
			Attributes = received.MessageAttributes ?? [],
			GroupId = received.Attributes?.GetValueOrDefault(GROUP_ATTRIBUTE),
			Message = new WorkflowTriggerMessage(
				string.IsNullOrEmpty(messageId) ? received.MessageId : messageId,
				Subject: null,
				ContentType: null,
				Encoding.UTF8.GetBytes(received.Body ?? ""),
				headers,
				sentAt),
		};
	}

	// The service is asked by name, and only the path of its answer is used
	/// <inheritdoc/>
	public async Task<string> GetQueueUrlAsync(string queue, CancellationToken cancellationToken)
	{
		GetQueueUrlResponse response = await _client.GetQueueUrlAsync(new GetQueueUrlRequest { QueueName = queue }, cancellationToken)
			.ConfigureAwait(false);
		return SqsQueueNames.QueueUrl(_endpoint, response.QueueUrl, queue);
	}
}
