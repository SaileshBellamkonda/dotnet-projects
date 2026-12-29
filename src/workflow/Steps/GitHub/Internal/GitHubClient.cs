// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Sends the requests of the GitHub steps over the client of a connection.</summary>
/// <param name="source">Where the connections are looked up.</param>
/// <param name="clients">Gives the client of a connection.</param>
/// <param name="redactor">Takes the secrets of a connection out of what GitHub sent.</param>
/// <param name="clock">Gives the time that the delay of a refusal is counted from.</param>
/// <param name="logger">Where a failed request is logged, if anywhere.</param>
/// <remarks>
/// A request other than GET is sent again only when GitHub refuses it for its rate. Every failure of a call is a <see cref="StepFailureException"/>;
/// what it quotes of an answer has the secrets of the connection taken out and is cut.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed partial class GitHubClient(
	IConnectionSource source,
	IConnectionHttpClientProvider clients,
	IConnectionRedactor redactor,
	TimeProvider clock,
	ILogger? logger)
{
	// GitHub names its second kind of limit in the message only, sometimes without a header that says how long to wait
	private const string SECONDARY_LIMIT = "secondary rate limit";

	private const int MAX_ERRORS = 5;

	private readonly GitHubRateLimitHintParser _limits = new();

	/// <summary>Reads one resource.</summary>
	/// <typeparam name="TReply">The type of the body.</typeparam>
	/// <param name="call">The step and its connection.</param>
	/// <param name="path">The path below the base address of the connection, with its values escaped.</param>
	/// <param name="replyType">How the body is read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	public async Task<GitHubReply<TReply>> GetAsync<TReply>(
		GitHubCall call, string path, JsonTypeInfo<TReply> replyType, CancellationToken cancellationToken)
		where TReply : class
	{
		Answer answer = await ExchangeAsync(call, HttpMethod.Get, path, content: null, cancellationToken).ConfigureAwait(false);
		return new GitHubReply<TReply>(Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction);
	}

	/// <summary>Sends a write with a JSON body.</summary>
	/// <typeparam name="TBody">The type of the body of the request.</typeparam>
	/// <typeparam name="TReply">The type of the body of the answer.</typeparam>
	/// <param name="call">The step and its connection.</param>
	/// <param name="method">The method.</param>
	/// <param name="path">The path below the base address of the connection, with its values escaped.</param>
	/// <param name="body">The body.</param>
	/// <param name="bodyType">How the body of the request is written.</param>
	/// <param name="replyType">How the body of the answer is read.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the request.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the answer, whose body is <see langword="null"/> when GitHub sends none.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	public async Task<GitHubReply<TReply?>> SendAsync<TBody, TReply>(
		GitHubCall call, HttpMethod method, string path, TBody body, JsonTypeInfo<TBody> bodyType, JsonTypeInfo<TReply> replyType,
		CancellationToken cancellationToken)
		where TReply : class
	{
		using ByteArrayContent content = new(JsonSerializer.SerializeToUtf8Bytes(body, bodyType));
		content.Headers.ContentType = new MediaTypeHeaderValue("application/json", "utf-8");

		Answer answer = await ExchangeAsync(call, method, path, content, cancellationToken).ConfigureAwait(false);
		return new GitHubReply<TReply?>(answer.Body.Length == 0 ? null : Read(answer.Body, replyType) ?? throw NoResult(call), answer.Redaction);
	}

	/// <summary>Reads a list, page by page.</summary>
	/// <typeparam name="TItem">The type of an item.</typeparam>
	/// <param name="call">The step and its connection.</param>
	/// <param name="path">The path below the base address of the connection, with its values escaped and without <c>per_page</c>.</param>
	/// <param name="pageType">How a page is read.</param>
	/// <param name="maxItems">The most items to read, at most <see cref="GitHubLimits.MAX_ITEMS"/>.</param>
	/// <param name="until">Says at which item no more is needed, or <see langword="null"/> to read the list.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the requests.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the items, and whether GitHub has more than these.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxItems"/> is not above zero.</exception>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses a request or does not answer it.</exception>
	public async Task<GitHubReply<IReadOnlyList<TItem>>> ListAsync<TItem>(
		GitHubCall call, string path, JsonTypeInfo<List<TItem>> pageType, int maxItems, Predicate<TItem>? until, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxItems);

		int most = Math.Min(maxItems, GitHubLimits.MAX_ITEMS);
		int query = path.IndexOf('?', StringComparison.Ordinal);
		string route = query < 0 ? path : path[..query];
		string page = string.Create(
			CultureInfo.InvariantCulture, $"{path}{(query < 0 ? '?' : '&')}per_page={Math.Min(most, GitHubLimits.PAGE_SIZE)}");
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
			if (pages >= GitHubLimits.MAX_PAGES || !requested.Add(page))
			{
				return Cut(truncated: true);
			}

			GitHubReply<IReadOnlyList<TItem>> Cut(bool truncated) => new(items, answer.Redaction, truncated);
		}
	}

	/// <summary>Builds the failure of a call whose answer does not hold what it should.</summary>
	/// <param name="call">The step and its connection.</param>
	/// <returns>The failure.</returns>
	public static StepFailureException NoResult(GitHubCall call)
		=> new($"{call.Step} through the connection '{call.Connection}' got an answer without its result.", (FailureDetails?)null);

	private async Task<Answer> ExchangeAsync(
		GitHubCall call, HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
	{
		try
		{
			ConnectionDefinition connection = await source.GetForStepAsync(call.Connection, call.StepName, cancellationToken).ConfigureAwait(false);
			HttpClient client = await clients.GetClientAsync(connection.Name, call.StepName, cancellationToken).ConfigureAwait(false);
			using HttpRequestMessage request = new(method, ConnectionRequestUri.Create(connection.Name, client.BaseAddress!, path))
			{
				Content = content,
			};
			GitHubRequestHeaders.Add(request, connection);
			if (method != HttpMethod.Get)
			{
				// A write is sent again only when GitHub refused it for its rate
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
		GitHubCall call, ConnectionDefinition connection, HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken)
	{
		try
		{
			using HttpResponseMessage response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
			byte[] body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			IConnectionRedaction redaction = await redactor.CreateAsync(connection, request, cancellationToken).ConfigureAwait(false);
			return response.IsSuccessStatusCode
				? new Answer(body, GitHubLinkHeader.NextQuery(response, request.RequestUri!), redaction)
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

	private StepFailureException Refusal(GitHubCall call, HttpResponseMessage response, byte[] body, IConnectionRedaction redaction)
	{
		int status = (int)response.StatusCode;
		GitHubErrorReply? error = Read(body, GitHubJsonContext.Default.GitHubErrorReply);
		bool limited = _limits.TryGetRetryDelay(response, clock.GetUtcNow(), out TimeSpan delay);
		if (!limited && response.StatusCode == HttpStatusCode.Forbidden
			&& error?.Message?.Contains(SECONDARY_LIMIT, StringComparison.OrdinalIgnoreCase) == true)
		{
			limited = true;
			delay = GitHubRateLimitHintParser.DefaultDelay;
		}

		if (limited)
		{
			string seconds = ((long)Math.Ceiling(delay.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			string refused = $"{call.Step} through the connection '{call.Connection}' was refused for its rate; GitHub asks to wait {seconds} seconds.";
			Log(call, refused);
			return new StepFailureException(refused, new FailureDetails(
				typeof(StepFailureException).FullName!,
				refused,
				properties: new Dictionary<string, string>(StringComparer.Ordinal) { [WorkflowFailureProperties.RETRY_AFTER_SECONDS] = seconds },
				category: FailureCategory.Transient));
		}

		string message = string.Create(
			CultureInfo.InvariantCulture, $"{call.Step} through the connection '{call.Connection}' was refused with status {status}");
		string? said = error is null ? null : Describe(error);
		if (!string.IsNullOrEmpty(said))
		{
			// Redacted before it is cut, so that half a secret does not survive
			message = $"{message}: {GitHubText.Cut(redaction.Redact(said), GitHubLimits.MAX_TEXT_LENGTH)}";
		}

		Log(call, message);
		return new StepFailureException(message, (FailureDetails?)null);
	}

	// The message, and after it what GitHub names as wrong, such as "Issue title missing_field"
	private static string Describe(GitHubErrorReply error)
	{
		StringBuilder text = new(error.Message);
		if (error.Errors.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in error.Errors.EnumerateArray().Take(MAX_ERRORS))
			{
				string part = item.ValueKind switch
				{
					JsonValueKind.String => item.GetString()!,
					JsonValueKind.Object => string.Join(' ', Members(item, "resource", "field", "code", "message")),
					_ => string.Empty,
				};
				if (part.Length > 0)
				{
					_ = text.Append("; ").Append(part);
				}
			}
		}

		return text.ToString();
	}

	private static IEnumerable<string> Members(JsonElement item, params string[] names)
	{
		foreach (string name in names)
		{
			if (item.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String)
			{
				yield return value.GetString()!;
			}
		}
	}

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

	private void Log(GitHubCall call, string error)
	{
		if (logger is not null)
		{
			LogFailedCall(logger, call.Step, call.Connection, error);
		}
	}

	[LoggerMessage(EventId = 2401, Level = LogLevel.Warning, Message = "{Step} through the connection '{Connection}' failed: {Error}")]
	private static partial void LogFailedCall(ILogger logger, string step, string connection, string error);

	private sealed record Answer(byte[] Body, string? NextQuery, IConnectionRedaction Redaction);
}
