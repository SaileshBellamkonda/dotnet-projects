// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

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

	private const string TEXT = "String";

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
		string queueUrl = await ResolveAsync(request.Queue, cancellationToken).ConfigureAwait(false);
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
	public void Dispose() => _client.Dispose();

	// The service is asked by name, and only the path of its answer is used
	private async Task<string> ResolveAsync(string queue, CancellationToken cancellationToken)
	{
		GetQueueUrlResponse response = await _client.GetQueueUrlAsync(new GetQueueUrlRequest { QueueName = queue }, cancellationToken)
			.ConfigureAwait(false);
		return SqsQueueNames.QueueUrl(_endpoint, response.QueueUrl, queue);
	}
}
