// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Ui;

/// <summary>The screens with the log module added and the API answered by a stub.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class for public xUnit test classes; must be public so they can derive from it.")]
public abstract class LogUiTestContext : BunitContext
{
	/// <summary>Adds what the screens need.</summary>
	protected LogUiTestContext()
	{
		Services.AddLumeo();
		JSInterop.Mode = JSRuntimeMode.Loose;
		AddAuthorization().SetAuthorized("operator");
		Services.AddLogMgmtUi(Configuration());
		Services.AddSingleton(_ => LogMgmtApiClientFactory.Create(Api.Client()));
		Services.AddSingleton(_ => LogMgmtApiClientFactory.CreateHoldClient(Api.Client()));
		Services.AddSingleton<TimeProvider>(Clock);
	}

	private protected StubLogApi Api { get; } = new();

	private protected FixedTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 3, 2, 12, 0, 0, TimeSpan.Zero));

	internal static IConfiguration Configuration(string? address = "http://localhost/unused") => new ConfigurationBuilder()
		.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { ["LogMgmtApi:BaseAddress"] = address })
		.Build();
}

/// <summary>A clock that stands still.</summary>
internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
	public DateTimeOffset Now { get; set; } = now;

	public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>Answers the API: each request takes the next answer of the queue, or the last one again.</summary>
internal sealed class StubLogApi : HttpMessageHandler
{
	private readonly Queue<Func<Task<(HttpStatusCode Status, string Body)>>> _answers = new();

	private Func<Task<(HttpStatusCode Status, string Body)>> _last = static () => Task.FromResult((HttpStatusCode.OK, """{"entries":[]}"""));

	public List<(string Method, Uri Uri, string? Body)> Requests { get; } = [];

	public void Answer(string body, HttpStatusCode status = HttpStatusCode.OK) => _answers.Enqueue(() => Task.FromResult((status, body)));

	/// <summary>The media type of the next answers, instead of the one the status implies.</summary>
	public string? MediaType { get; set; }

	public TaskCompletionSource<(HttpStatusCode Status, string Body)> Hold()
	{
		TaskCompletionSource<(HttpStatusCode Status, string Body)> held = new();
		_answers.Enqueue(() => held.Task);

		return held;
	}

	public void Fail() => _answers.Enqueue(static () => Task.FromException<(HttpStatusCode, string)>(new HttpRequestException("unreachable")));

	public CancellationToken LastCancellation { get; private set; }

	public HttpClient Client() => new(this, disposeHandler: false) { BaseAddress = new Uri("http://localhost/") };

	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		string? body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		Requests.Add((request.Method.Method, request.RequestUri!, body));
		LastCancellation = cancellationToken;
		if (_answers.Count > 0)
		{
			_last = _answers.Dequeue();
		}

		(HttpStatusCode status, string answer) = await _last().WaitAsync(cancellationToken).ConfigureAwait(false);

		return new HttpResponseMessage(status)
		{
			Content = new StringContent(answer, Encoding.UTF8, MediaType ?? (status == HttpStatusCode.OK ? "application/json" : "application/problem+json")),
			RequestMessage = request,
		};
	}
}
