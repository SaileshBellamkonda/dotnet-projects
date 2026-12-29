// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Sends the requests of the Azure DevOps steps through named connections and reads what Azure DevOps answers.</summary>
/// <param name="source">Reads the connections.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what Azure DevOps sends back.</param>
/// <param name="clock">Says how long a refusal for the rate asks to wait.</param>
/// <param name="logger">The log of failed calls, or <see langword="null"/> for none.</param>
/// <remarks>
/// A write is repeated by the connection only when Azure DevOps refuses it for its rate. Every text of an answer that leaves this class or a
/// <see cref="AzureDevOpsReply{T}"/> has been redacted, and redacted before it was cut.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class AzureDevOpsClient(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger? logger)
{
	private const string JSON_MEDIA_TYPE = "application/json";

	private const string PATCH_MEDIA_TYPE = "application/json-patch+json";

	// Names the next page of a list
	private const string CONTINUATION_HEADER = "x-ms-continuationtoken";

	private readonly AzureDevOpsRateLimitHintParser _limits = new();

	/// <summary>Reads one resource.</summary>
	/// <typeparam name="TReply">The type of the answer.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="path">The path below the base address of the connection, with every value escaped.</param>
	/// <param name="replyType">The JSON metadata of the answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<AzureDevOpsReply<TReply>> GetAsync<TReply>(
		AzureDevOpsCall call, string path, JsonTypeInfo<TReply> replyType, CancellationToken cancellationToken)
		where TReply : class
	{
		Answer answer = await ExchangeAsync(call, HttpMethod.Get, path, content: null, cancellationToken).ConfigureAwait(false);
		return new AzureDevOpsReply<TReply>(
			Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction, BaseAddress: answer.BaseAddress);
	}

	/// <summary>Reads one resource that need not be there.</summary>
	/// <typeparam name="TReply">The type of the answer.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="path">The path below the base address of the connection, with every value escaped.</param>
	/// <param name="replyType">The JSON metadata of the answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, or <see langword="null"/> when Azure DevOps answers with status 404.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<AzureDevOpsReply<TReply>?> FindAsync<TReply>(
		AzureDevOpsCall call, string path, JsonTypeInfo<TReply> replyType, CancellationToken cancellationToken)
		where TReply : class
	{
		Answer answer = await ExchangeAsync(call, HttpMethod.Get, path, content: null, cancellationToken, mayBeMissing: true)
			.ConfigureAwait(false);
		return answer.Missing
			? null
			: new AzureDevOpsReply<TReply>(
				Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction, BaseAddress: answer.BaseAddress);
	}

	/// <summary>Changes something.</summary>
	/// <typeparam name="TBody">The type of the body.</typeparam>
	/// <typeparam name="TReply">The type of the answer.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="method">The method of the request.</param>
	/// <param name="path">The path below the base address of the connection, with every value escaped.</param>
	/// <param name="body">The body.</param>
	/// <param name="bodyType">The JSON metadata of the body.</param>
	/// <param name="replyType">The JSON metadata of the answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whose body is <see langword="null"/> when Azure DevOps sends none.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public Task<AzureDevOpsReply<TReply?>> SendAsync<TBody, TReply>(
		AzureDevOpsCall call, HttpMethod method, string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : class
		=> WriteAsync(call, method, path, JsonSerializer.SerializeToUtf8Bytes(body, bodyType), JSON_MEDIA_TYPE, replyType, cancellationToken);

	/// <summary>Creates or changes a work item, which takes a JSON patch document.</summary>
	/// <typeparam name="TReply">The type of the answer.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="method">The method of the request.</param>
	/// <param name="path">The path below the base address of the connection, with every value escaped.</param>
	/// <param name="document">The operations of the document.</param>
	/// <param name="replyType">The JSON metadata of the answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whose body is <see langword="null"/> when Azure DevOps sends none.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public Task<AzureDevOpsReply<TReply?>> SendDocumentAsync<TReply>(
		AzureDevOpsCall call, HttpMethod method, string path, IReadOnlyList<AzureDevOpsPatchOperation> document, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : class
		=> WriteAsync(
			call, method, path,
			JsonSerializer.SerializeToUtf8Bytes(document, AzureDevOpsJsonContext.Default.IReadOnlyListAzureDevOpsPatchOperation),
			PATCH_MEDIA_TYPE, replyType, cancellationToken);

	/// <summary>Reads a list, over as many pages as it takes and the bounds allow.</summary>
	/// <typeparam name="TItem">The type of an item.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="path">The path below the base address of the connection, with its query and every value escaped.</param>
	/// <param name="pageType">The JSON metadata of one page.</param>
	/// <param name="maxItems">The most items wanted; never more than <see cref="AzureDevOpsLimits.MAX_ITEMS"/> are read.</param>
	/// <param name="until">Ends the reading at the first item it is true for, which is then the last one, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the items, and in <see cref="AzureDevOpsReply{T}.Truncated"/> whether there are more.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxItems"/> is not above zero.</exception>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<AzureDevOpsReply<IReadOnlyList<TItem>>> ListAsync<TItem>(
		AzureDevOpsCall call, string path, JsonTypeInfo<AzureDevOpsList<TItem>> pageType, int maxItems, Predicate<TItem>? until,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxItems);

		int most = Math.Min(maxItems, AzureDevOpsLimits.MAX_ITEMS);
		HashSet<string> requested = new(StringComparer.Ordinal);
		List<TItem> items = [];
		string page = path;

		for (int pages = 1; ; pages++)
		{
			Answer answer = await ExchangeAsync(call, HttpMethod.Get, page, content: null, cancellationToken).ConfigureAwait(false);
			List<TItem> found = Read(answer.Body, pageType)?.Value ?? throw NoResult(call);
			for (int index = 0; index < found.Count; index++)
			{
				items.Add(found[index]);
				if (items.Count == most || until?.Invoke(found[index]) == true)
				{
					return Cut(index < found.Count - 1 || answer.ContinuationToken is not null);
				}
			}

			if (answer.ContinuationToken is not { } token)
			{
				return Cut(truncated: false);
			}

			// A service that names a page again would be read for ever
			if (pages >= AzureDevOpsLimits.MAX_PAGES || !requested.Add(token))
			{
				return Cut(truncated: true);
			}

			page = $"{AzureDevOpsPaths.Versioned(path, AzureDevOpsApiVersions.REST)}&continuationToken={Uri.EscapeDataString(token)}";

			AzureDevOpsReply<IReadOnlyList<TItem>> Cut(bool truncated) => new(items, answer.Redaction, truncated);
		}
	}

	/// <summary>The failure of an answer that does not hold what was asked for.</summary>
	/// <param name="call">The call.</param>
	/// <returns>The failure, which quotes nothing of the answer.</returns>
	public static StepFailureException NoResult(AzureDevOpsCall call)
		=> new($"{call.Step} through the connection '{call.Connection}' got an answer without its result.", (FailureDetails?)null);

	private async Task<AzureDevOpsReply<TReply?>> WriteAsync<TReply>(
		AzureDevOpsCall call, HttpMethod method, string path, byte[] body, string mediaType, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : class
	{
		using ByteArrayContent content = new(body);
		content.Headers.ContentType = new MediaTypeHeaderValue(mediaType, "utf-8");

		Answer answer = await ExchangeAsync(call, method, path, content, cancellationToken).ConfigureAwait(false);
		return new AzureDevOpsReply<TReply?>(
			answer.Body.Length == 0 ? null : Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction, BaseAddress: answer.BaseAddress);
	}

	private async Task<Answer> ExchangeAsync(
		AzureDevOpsCall call, HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken,
		bool mayBeMissing = false)
	{
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(call.Connection, call.StepName, cancellationToken).ConfigureAwait(false);
			HttpClient client = await clients.GetClientAsync(connection.Name, call.StepName, cancellationToken).ConfigureAwait(false);
			using HttpRequestMessage request = new(
				method,
				ConnectionRequestUri.Create(
					connection.Name, client.BaseAddress!, AzureDevOpsPaths.Versioned(path, AzureDevOpsApiVersions.REST)))
			{
				Content = content,
			};
			AzureDevOpsRequestHeaders.Add(request);
			if (method != HttpMethod.Get)
			{
				// A write is sent again only when Azure DevOps refused it for its rate
				request.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.RateLimitOnly);
			}

			return await SendRequestAsync(call, connection, client, request, mayBeMissing, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is ConnectionException or ArgumentException or InvalidOperationException)
		{
			// These are written here or by the connection and quote nothing of the service
			throw new StepFailureException(exception.Message, exception);
		}
	}

	private async Task<Answer> SendRequestAsync(
		AzureDevOpsCall call, ConnectionDefinition connection, HttpClient client, HttpRequestMessage request, bool mayBeMissing,
		CancellationToken cancellationToken)
	{
		try
		{
			using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false);

			if (mayBeMissing && response.StatusCode == HttpStatusCode.NotFound)
			{
				return new Answer([], ContinuationToken: null, redaction, client.BaseAddress!, Missing: true);
			}

			// The status 203 is a successful one, and carries the sign-in page for a credential that is not taken
			return response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NonAuthoritativeInformation
				? new Answer(body, ContinuationToken(response), redaction, client.BaseAddress!)
				: throw Refusal(call, response, body, redaction);
		}
		catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			if (logger is not null)
			{
				IConnectionRedaction redaction = await redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false);
				LogFailedCall(logger, call.Step, connection.Name, redaction.Redact(Messages(exception)));
			}

			// The exception of the client is not kept: its message can quote the service.
			throw new ConnectionException(
				connection.Name, exception is OperationCanceledException ? ConnectionFailureReason.Timeout : ConnectionFailureReason.Unreachable);
		}
	}

	private StepFailureException Refusal(AzureDevOpsCall call, HttpResponseMessage response, byte[] body, IConnectionRedaction redaction)
	{
		if (_limits.TryGetRetryDelay(response, clock.GetUtcNow(), out TimeSpan delay))
		{
			string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			string refused = $"{call.Step} through the connection '{call.Connection}' was refused for its rate; "
				+ $"Azure DevOps asks to wait {seconds} seconds.";
			Log(call, refused);
			return new StepFailureException(refused, new FailureDetails(
				typeof(StepFailureException).FullName!,
				refused,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { [WorkflowFailureProperties.RETRY_AFTER_SECONDS] = seconds },
				category: FailureCategory.Transient));
		}

		string message = response.StatusCode == HttpStatusCode.NonAuthoritativeInformation
			? $"{call.Step} through the connection '{call.Connection}' was not signed in: Azure DevOps answered with its sign-in page "
				+ "(status 203). Check the credential of the connection."
			: Refused(call, response.StatusCode, body, redaction);
		Log(call, message);
		return new StepFailureException(message, (FailureDetails?)null);
	}

	private static string Refused(AzureDevOpsCall call, HttpStatusCode status, byte[] body, IConnectionRedaction redaction)
	{
		string message = string.Create(
			CultureInfo.InvariantCulture, $"{call.Step} through the connection '{call.Connection}' was refused with status {(int)status}");
		return Read(body, AzureDevOpsJsonContext.Default.AzureDevOpsErrorReply) is { Message.ValueKind: JsonValueKind.String } error
			&& error.Message.GetString() is { Length: > 0 } said
				// Redacted before it is cut, so that half a secret does not survive
				? $"{message}: {AzureDevOpsText.Cut(redaction.Redact(said), AzureDevOpsLimits.MAX_TEXT_LENGTH)}"
				: message;
	}

	private static string? ContinuationToken(HttpResponseMessage response)
		=> response.Headers.TryGetValues(CONTINUATION_HEADER, out IEnumerable<string>? values)
			&& values.FirstOrDefault() is { Length: > 0 } token
				? token
				: null;

	private static T? Read<T>(byte[] body, JsonTypeInfo<T> type)
		where T : class
	{
		try
		{
			return JsonSerializer.Deserialize(body, type);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Such as the page of a proxy. The message is not kept: it can quote the body.
			return null;
		}
	}

	private static string Messages(Exception exception)
	{
		StringBuilder text = new(exception.Message);
		for (Exception? inner = exception.InnerException; inner is not null; inner = inner.InnerException)
		{
			_ = text.Append(' ').Append(inner.Message);
		}

		return text.ToString();
	}

	private void Log(AzureDevOpsCall call, string error)
	{
		if (logger is not null)
		{
			LogFailedCall(logger, call.Step, call.Connection, error);
		}
	}

	[LoggerMessage(EventId = 2421, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedCall(ILogger logger, string step, string connection, string error);

	private sealed record Answer(
		byte[] Body, string? ContinuationToken, IConnectionRedaction Redaction, Uri BaseAddress, bool Missing = false);
}
