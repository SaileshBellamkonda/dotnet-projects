// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Sends the requests of the GitLab steps through named connections and reads what GitLab answers.</summary>
/// <param name="source">Reads the connections.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what GitLab sends back.</param>
/// <param name="clock">Says how long a refusal for the rate asks to wait.</param>
/// <param name="logger">The log of failed calls, or <see langword="null"/> for none.</param>
/// <remarks>
/// A write is repeated by the connection only when GitLab refuses it for its rate. Every text of an answer that leaves this class or a
/// <see cref="GitLabReply{T}"/> has been redacted, and redacted before it was cut.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class GitLabClient(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger? logger)
{
	// How many entries of one part of a refusal a failure names
	private const int MAX_ERRORS = 5;

	private readonly GitLabRateLimitHintParser _limits = new();

	/// <summary>Reads one resource.</summary>
	/// <typeparam name="TReply">The type of the answer.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="path">The path below the base address of the connection, with every value escaped.</param>
	/// <param name="replyType">The JSON metadata of the answer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<GitLabReply<TReply>> GetAsync<TReply>(
		GitLabCall call, string path, JsonTypeInfo<TReply> replyType, CancellationToken cancellationToken)
		where TReply : class
	{
		Answer answer = await ExchangeAsync(call, HttpMethod.Get, path, content: null, cancellationToken).ConfigureAwait(false);
		return new GitLabReply<TReply>(Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction);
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
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whose body is <see langword="null"/> when GitLab sends none.</returns>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<GitLabReply<TReply?>> SendAsync<TBody, TReply>(
		GitLabCall call, HttpMethod method, string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : class
	{
		using ByteArrayContent content = new(JsonSerializer.SerializeToUtf8Bytes(body, bodyType));
		content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");

		Answer answer = await ExchangeAsync(call, method, path, content, cancellationToken).ConfigureAwait(false);
		return new GitLabReply<TReply?>(answer.Body.Length == 0 ? null : Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction);
	}

	/// <summary>Reads a list, over as many pages as it takes and the bounds allow.</summary>
	/// <typeparam name="TItem">The type of an item.</typeparam>
	/// <param name="call">The call.</param>
	/// <param name="path">The path below the base address of the connection, with its query and every value escaped, without <c>per_page</c>.</param>
	/// <param name="pageType">The JSON metadata of one page.</param>
	/// <param name="maxItems">The most items wanted; never more than <see cref="GitLabLimits.MAX_ITEMS"/> are read.</param>
	/// <param name="until">Ends the reading at the first item it is true for, which is then the last one, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the call.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the items, and in <see cref="GitLabReply{T}.Truncated"/> whether there are more.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxItems"/> is not above zero.</exception>
	/// <exception cref="StepFailureException">The call cannot be made or has no usable answer.</exception>
	public async Task<GitLabReply<IReadOnlyList<TItem>>> ListAsync<TItem>(
		GitLabCall call, string path, JsonTypeInfo<List<TItem>> pageType, int maxItems, Predicate<TItem>? until, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxItems);

		int most = Math.Min(maxItems, GitLabLimits.MAX_ITEMS);
		int query = path.IndexOf('?', StringComparison.Ordinal);
		string route = query < 0 ? path : path[..query];
		string page = string.Create(
			CultureInfo.InvariantCulture, $"{path}{(query < 0 ? '?' : '&')}per_page={Math.Min(most, GitLabLimits.PAGE_SIZE)}");
		HashSet<string> requested = new(StringComparer.Ordinal) { page };
		List<TItem> items = [];

		for (int pages = 1; ; pages++)
		{
			Answer answer = await ExchangeAsync(call, HttpMethod.Get, page, content: null, cancellationToken).ConfigureAwait(false);
			List<TItem> found = Read(answer.Body, pageType) ?? throw NoResult(call);
			for (int index = 0; index < found.Count; index++)
			{
				items.Add(found[index]);
				if (items.Count == most || until?.Invoke(found[index]) == true)
				{
					return Cut(index < found.Count - 1 || answer.NextQuery is not null);
				}
			}

			if (answer.NextQuery is not { } next)
			{
				return Cut(truncated: false);
			}

			page = route + next;

			// A service that names a page again would be read for ever
			if (pages >= GitLabLimits.MAX_PAGES || !requested.Add(page))
			{
				return Cut(truncated: true);
			}

			GitLabReply<IReadOnlyList<TItem>> Cut(bool truncated) => new(items, answer.Redaction, truncated);
		}
	}

	/// <summary>The failure of an answer that does not hold what was asked for.</summary>
	/// <param name="call">The call.</param>
	/// <returns>The failure, which quotes nothing of the answer.</returns>
	public static StepFailureException NoResult(GitLabCall call)
		=> new($"{call.Step} through the connection '{call.Connection}' got an answer without its result.", (FailureDetails?)null);

	private async Task<Answer> ExchangeAsync(
		GitLabCall call, HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
	{
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(call.Connection, call.StepName, cancellationToken).ConfigureAwait(false);
			HttpClient client = await clients.GetClientAsync(connection.Name, call.StepName, cancellationToken).ConfigureAwait(false);
			using HttpRequestMessage request = new(method, ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, path))
			{
				Content = content,
			};
			GitLabRequestHeaders.Add(request);
			if (method != HttpMethod.Get)
			{
				// A write is sent again only when GitLab refused it for its rate
				request.Options.Set(ConnectionRequestOptions.RetryMode, ConnectionRetryMode.RateLimitOnly);
			}

			return await SendRequestAsync(call, connection, client, request, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is ConnectionException or ArgumentException or InvalidOperationException)
		{
			// These are written here or by the connection and quote nothing of the service
			throw new StepFailureException(exception.Message, exception);
		}
	}

	private async Task<Answer> SendRequestAsync(
		GitLabCall call, ConnectionDefinition connection, HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken)
	{
		try
		{
			using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false);
			return response.IsSuccessStatusCode
				? new Answer(body, GitLabLinkHeader.NextQuery(response, request.RequestUri!), redaction)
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

	private StepFailureException Refusal(GitLabCall call, HttpResponseMessage response, byte[] body, IConnectionRedaction redaction)
	{
		if (_limits.TryGetRetryDelay(response, clock.GetUtcNow(), out TimeSpan delay))
		{
			string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			string refused = $"{call.Step} through the connection '{call.Connection}' was refused for its rate; GitLab asks to wait {seconds} seconds.";
			Log(call, refused);
			return new StepFailureException(refused, new FailureDetails(
				typeof(StepFailureException).FullName!,
				refused,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { [WorkflowFailureProperties.RETRY_AFTER_SECONDS] = seconds },
				category: FailureCategory.Transient));
		}

		string message = string.Create(
			CultureInfo.InvariantCulture,
			$"{call.Step} through the connection '{call.Connection}' was refused with status {(int)response.StatusCode}");
		string said = Read(body, GitLabJsonContext.Default.GitLabErrorReply) is { } error ? Describe(error) : string.Empty;
		if (said.Length > 0)
		{
			// Redacted before it is cut, so that half a secret does not survive
			message = $"{message}: {GitLabText.Cut(redaction.Redact(said), GitLabLimits.MAX_TEXT_LENGTH)}";
		}

		Log(call, message);
		return new StepFailureException(message, (FailureDetails?)null);
	}

	// Such as "title can't be blank; labels is invalid" or "insufficient_scope; The request requires higher privileges"
	private static string Describe(GitLabErrorReply error)
		=> string.Join("; ", [.. Parts(error.Message), .. Parts(error.Error), .. Parts(error.ErrorDescription)]);

	// A text, a list of texts, or per member of the input what is wrong with it
	private static IEnumerable<string> Parts(JsonElement element)
		=> element.ValueKind switch
		{
			JsonValueKind.String => element.GetString() is { Length: > 0 } text ? [text] : [],
			JsonValueKind.Array => element.EnumerateArray().Take(MAX_ERRORS).SelectMany(static item => Parts(item)),
			JsonValueKind.Object => element.EnumerateObject().Take(MAX_ERRORS)
				.Select(static member => $"{member.Name} {string.Join(", ", Parts(member.Value))}"),
			_ => [],
		};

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

	private void Log(GitLabCall call, string error)
	{
		if (logger is not null)
		{
			LogFailedCall(logger, call.Step, call.Connection, error);
		}
	}

	[LoggerMessage(EventId = 2411, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedCall(ILogger logger, string step, string connection, string error);

	private sealed record Answer(byte[] Body, string? NextQuery, IConnectionRedaction Redaction);
}
