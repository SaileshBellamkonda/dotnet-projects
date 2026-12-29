// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net;

using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// The acknowledge link: opening it changes nothing, confirming it acknowledges once, whoever comes second learns that
/// the alert is taken, every other failure looks the same, and the token stays out of logs, traces and answers. A failed
/// acknowledge must leave the link usable, else a page is lost without anyone noticing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AcknowledgeRouteTests : IDisposable
{
	private static readonly string[] _externalMarks = ["http:", "https:", "src=", "href=", "<script", "url(", "@import"];

	private static readonly string[] _pathTags = ["url.path", "url.full", "http.target", "http.url"];

	private readonly FakeTokenStore _tokens = new();

	private readonly Fake<IOpsRotaPlusAlertService> _service = Fake<IOpsRotaPlusAlertService>.New();

	private readonly Fake<IOpsRotaPlusDataOperations> _data = Fake<IOpsRotaPlusDataOperations>.New();

	private readonly CapturedLogs _logs = new();

	public AcknowledgeRouteTests()
	{
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync), Samples.User("bob", Samples.OtherId) with { FullName = "Bob Builder" });
		_service.Returns(nameof(IOpsRotaPlusAlertService.AcknowledgeAsync), _ =>
		{
			AlertStatus before = _tokens.Status;
			_tokens.Calls.Add("acknowledge");

			if (before is AlertStatus.Open or AlertStatus.Unacknowledged)
			{
				_tokens.Status = AlertStatus.Acknowledged;
				_tokens.AcknowledgedAt = Samples.Time;
			}

			return (AlertStatus?)before;
		});
	}

	private string Path => $"/opsrotaplus/v1/ack/{_tokens.Token}";

	public void Dispose() => _logs.Dispose();

	[Fact]
	public async Task OpeningTheLinkTwice_ChangesNothing()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode first, string page) = await SendAsync(client, HttpMethod.Get, Path).ConfigureAwait(true);
		(HttpStatusCode second, string again) = await SendAsync(client, HttpMethod.Get, Path).ConfigureAwait(true);

		Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (first, second));
		Assert.Contains("<form method=\"post\">", page, StringComparison.Ordinal);
		Assert.Equal(page, again);
		Assert.Equal((false, AlertStatus.Open), (_tokens.Used, _tokens.Status));
		Assert.Equal(["find", "find"], _tokens.Calls);
		Assert.Empty(_service.Calls);
	}

	[Theory]
	[InlineData(AlertStatus.Open)]
	[InlineData(AlertStatus.Unacknowledged)]
	public async Task Confirming_AcknowledgesAsTheUserOfTheToken_ThenUsesTheToken(AlertStatus status)
	{
		_tokens.Status = status;
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode code, string page) = await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, code);
		Assert.Contains("You have acknowledged the alert.", page, StringComparison.Ordinal);
		FakeCall call = Assert.Single(_service.Calls);
		Assert.Equal(Samples.Id, call.Arguments[0]);
		Assert.Equal(new AlertActor { UserId = Samples.OtherId, Name = "bob" }, call.Arguments[1]);
		Assert.Equal("bob", call.Actor);
		Assert.Equal(["find", "acknowledge", "consume"], _tokens.Calls);
	}

	// A missed deadline and a reassignment make an acknowledged alert open again. Sending the confirmation once more, or
	// opening the old message, must not take it a second time: the new page would be silenced unnoticed.
	[Theory]
	[InlineData("GET")]
	[InlineData("POST")]
	public async Task AUsedLink_DoesNotAcknowledgeTheAlertThatIsOpenAgain(string method)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();
		await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true);
		_tokens.Status = AlertStatus.Open;
		_tokens.AcknowledgedAt = null;

		(HttpStatusCode code, _) = await SendAsync(client, new HttpMethod(method), Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, code);
		Assert.Equal(AlertStatus.Open, _tokens.Status);
		Assert.Single(_service.Calls);
	}

	[Theory]
	[InlineData("GET")]
	[InlineData("POST")]
	public async Task EveryOtherFailure_LooksTheSame(string method)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();
		List<(HttpStatusCode, string)> answers = [];

		// Unknown, and two that cannot be a token at all.
		foreach (string token in new[] { new string('A', 43), "short", new string('!', 43) })
		{
			answers.Add(await SendAsync(client, new HttpMethod(method), $"/opsrotaplus/v1/ack/{Uri.EscapeDataString(token)}").ConfigureAwait(true));
		}

		_tokens.Expired = true;
		answers.Add(await SendAsync(client, new HttpMethod(method), Path).ConfigureAwait(true));
		_tokens.Status = AlertStatus.Acknowledged;
		answers.Add(await SendAsync(client, new HttpMethod(method), Path).ConfigureAwait(true));
		_tokens.Expired = false;

		_tokens.Status = AlertStatus.Open;
		_tokens.Used = true;
		answers.Add(await SendAsync(client, new HttpMethod(method), Path).ConfigureAwait(true));
		_tokens.Used = false;

		_tokens.Status = AlertStatus.Resolved;
		answers.Add(await SendAsync(client, new HttpMethod(method), Path).ConfigureAwait(true));

		Assert.Equal(HttpStatusCode.NotFound, Assert.Single(answers.Distinct()).Item1);
		Assert.Empty(_service.Calls);
		Assert.DoesNotContain("consume", _tokens.Calls);
	}

	[Theory]
	[InlineData("GET", false)]
	[InlineData("POST", false)]
	[InlineData("GET", true)]
	[InlineData("POST", true)]
	public async Task AnAcknowledgedAlert_IsSaidToBeTaken_WithoutANameOrAlertData(string method, bool used)
	{
		_tokens.Status = AlertStatus.Acknowledged;
		_tokens.AcknowledgedAt = Samples.Time;
		_tokens.Used = used;
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode code, string page) = await SendAsync(client, new HttpMethod(method), Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, code);
		Assert.Contains("already acknowledged", page, StringComparison.Ordinal);
		Assert.Contains("2026-03-01 08:00 UTC", page, StringComparison.Ordinal);
		Assert.DoesNotContain("<form", page, StringComparison.Ordinal);
		Assert.DoesNotContain("bob", page, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(Samples.Id.ToString(), page, StringComparison.Ordinal);
		Assert.Empty(_service.Calls);
		Assert.Equal(nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync), Assert.Single(_data.Calls).Name);
		Assert.Equal(["find"], _tokens.Calls);
	}

	// Somebody who was removed, or whose account was switched off after a phone was lost, must not silence a page.
	[Theory]
	[InlineData("GET", false, AlertStatus.Open)]
	[InlineData("POST", false, AlertStatus.Open)]
	[InlineData("GET", true, AlertStatus.Open)]
	[InlineData("POST", true, AlertStatus.Unacknowledged)]
	[InlineData("GET", false, AlertStatus.Acknowledged)]
	[InlineData("POST", true, AlertStatus.Acknowledged)]
	public async Task ALinkOfAMissingOrInactiveUser_LooksLikeAnyDeadLink_AndAcknowledgesNothing(string method, bool missing, AlertStatus status)
	{
		_tokens.Status = status;
		_data.Returns(nameof(IOpsRotaPlusDataOperations.GetUserByIdAsync), missing ? null : Samples.User("bob", Samples.OtherId) with { IsActive = false });
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode, string) answer = await SendAsync(client, new HttpMethod(method), Path).ConfigureAwait(true);
		(HttpStatusCode, string) unknown = await SendAsync(client, new HttpMethod(method), $"/opsrotaplus/v1/ack/{new string('A', 43)}").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, answer.Item1);
		Assert.Equal(unknown, answer);
		Assert.Empty(_service.Calls);
		Assert.DoesNotContain("consume", _tokens.Calls);
	}

	[Fact]
	public async Task AnAlertTakenBetweenTheReadAndTheAcknowledge_IsSaidToBeTaken()
	{
		_service.Returns(nameof(IOpsRotaPlusAlertService.AcknowledgeAsync), _ =>
		{
			_tokens.Status = AlertStatus.Acknowledged;
			_tokens.AcknowledgedAt = Samples.Time;
			return (AlertStatus?)AlertStatus.Acknowledged;
		});
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode code, string page) = await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, code);
		Assert.Contains("already acknowledged", page, StringComparison.Ordinal);
		Assert.Contains("2026-03-01 08:00 UTC", page, StringComparison.Ordinal);
		Assert.DoesNotContain("consume", _tokens.Calls);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(AlertStatus.Resolved)]
	public async Task AnAlertThatIsGoneOrResolvedMeanwhile_Answers404(AlertStatus? before)
	{
		_service.Returns(nameof(IOpsRotaPlusAlertService.AcknowledgeAsync), before);
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode code, _) = await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, code);
		Assert.False(_tokens.Used);
	}

	[Fact]
	public async Task AFailedAcknowledge_SaysSo_AndLeavesTheLinkUsable()
	{
		bool fail = true;
		_service.Returns(nameof(IOpsRotaPlusAlertService.AcknowledgeAsync), _ =>
		{
			if (fail)
			{
				throw new InvalidOperationException("the store is away");
			}

			_tokens.Status = AlertStatus.Acknowledged;
			return (AlertStatus?)AlertStatus.Open;
		});
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode failed, string page) = await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, failed);
		Assert.Contains("acknowledge the alert another way", page, StringComparison.Ordinal);
		Assert.DoesNotContain("the store is away", page, StringComparison.Ordinal);
		Assert.DoesNotContain("consume", _tokens.Calls);
		Assert.Contains(_logs.Entries, static entry => entry.Level == LogLevel.Error && entry.Category.StartsWith("GoldBull", StringComparison.Ordinal));

		fail = false;
		(HttpStatusCode retried, _) = await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, retried);
		Assert.Contains("consume", _tokens.Calls);
	}

	[Fact]
	public async Task AFailedUseOfTheToken_DoesNotHideThatTheAlertIsAcknowledged()
	{
		_tokens.ConsumeFailure = new InvalidOperationException("the store is away");
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode code, string page) = await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, code);
		Assert.Contains("You have acknowledged the alert.", page, StringComparison.Ordinal);
		Assert.Contains(_logs.Entries, static entry => entry.Level == LogLevel.Warning && entry.Category.StartsWith("GoldBull", StringComparison.Ordinal));
	}

	[Fact]
	public async Task AFailedRead_Answers503()
	{
		_tokens.FindFailure = new InvalidOperationException("the store is away");
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		(HttpStatusCode code, _) = await SendAsync(client, HttpMethod.Get, Path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.ServiceUnavailable, code);
	}

	// A scanner or a phone that gives up is no failure of the service, and an error for it would hide the real ones.
	[Theory]
	[InlineData("GET")]
	[InlineData("POST")]
	public async Task ACallerWhoGoesAway_IsNotLoggedAsAFailure(string method)
	{
		TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<int> answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_tokens.FindWait = async cancellationToken =>
		{
			reading.SetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
		};
		using ApiHost host = await StartAsync(configureApp: app => app.Use(async (context, next) =>
		{
			await next(context).ConfigureAwait(false);
			answered.SetResult(context.Response.StatusCode);
		})).ConfigureAwait(true);
		using HttpClient client = host.Client();
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		Uri link = new(Path, UriKind.Relative);
		Task<HttpResponseMessage> sent = method == "GET" ? client.GetAsync(link, caller.Token) : client.PostAsync(link, content: null, caller.Token);
		await reading.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);

		await caller.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => sent).ConfigureAwait(true);
		int status = await answered.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(StatusCodes.Status499ClientClosedRequest, status);
		Assert.DoesNotContain(_logs.Entries, static entry => entry.Level >= LogLevel.Warning && entry.Category.StartsWith("GoldBull", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("GET", false)]
	[InlineData("POST", false)]
	[InlineData("GET", true)]
	public async Task EveryAnswer_ForbidsCachingReferrersAndFraming_AndLoadsNothing(string method, bool unknown)
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();
		using HttpRequestMessage request = new(new HttpMethod(method), unknown ? "/opsrotaplus/v1/ack/unknown" : Path);

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		string page = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		AssertProtected(response);
		Assert.Equal("text/html", response.Content.Headers.ContentType!.MediaType);

		foreach (string external in _externalMarks)
		{
			Assert.DoesNotContain(external, page, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	public async Task ACaller_IsLimitedPerAddress_WithoutTakingFromOthers()
	{
		using ApiHost host = await StartAsync(new OpsRotaPlusApiOptions { AcknowledgeRequestsPerAddressPerMinute = 2, AcknowledgeRequestsPerMinute = 10 })
			.ConfigureAwait(true);
		using HttpClient client = host.Client();
		List<HttpStatusCode> codes = [];

		foreach (string address in new[] { "192.0.2.1", "192.0.2.1", "192.0.2.1", "192.0.2.2" })
		{
			codes.Add(await FromAsync(client, address).ConfigureAwait(true));
		}

		Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.OK], codes);
	}

	// One subscriber of IPv6 owns a whole /64, so all of it shares one limit.
	[Theory]
	[InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", HttpStatusCode.TooManyRequests)]
	[InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", HttpStatusCode.OK)]
	[InlineData("192.0.2.1", "::ffff:192.0.2.1", HttpStatusCode.TooManyRequests)]
	public async Task AnIPv6Caller_IsLimitedByItsNetwork(string first, string second, HttpStatusCode expected)
	{
		using ApiHost host = await StartAsync(new OpsRotaPlusApiOptions { AcknowledgeRequestsPerAddressPerMinute = 1, AcknowledgeRequestsPerMinute = 10 })
			.ConfigureAwait(true);
		using HttpClient client = host.Client();

		await FromAsync(client, first).ConfigureAwait(true);

		Assert.Equal(expected, await FromAsync(client, second).ConfigureAwait(true));
	}

	[Fact]
	public async Task AllCallersTogether_AreLimited_AndARefusalIsProtectedToo()
	{
		using ApiHost host = await StartAsync(new OpsRotaPlusApiOptions { AcknowledgeRequestsPerAddressPerMinute = 5, AcknowledgeRequestsPerMinute = 2 })
			.ConfigureAwait(true);
		using HttpClient client = host.Client();
		await FromAsync(client, "192.0.2.1").ConfigureAwait(true);
		await FromAsync(client, "192.0.2.2").ConfigureAwait(true);
		_tokens.Calls.Clear();
		using HttpRequestMessage request = new(HttpMethod.Post, Path);
		request.Headers.Add("X-Test-Address", "192.0.2.3");

		using HttpResponseMessage refused = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
		Assert.NotNull(refused.Headers.RetryAfter);
		AssertProtected(refused);
		Assert.Empty(_tokens.Calls);
	}

	// Twenty addresses that each use their own limit must not use up what everybody shares.
	[Fact]
	public async Task ByDefault_AFloodFromManyAddresses_LeavesAPagedPersonTheLink()
	{
		using ApiHost host = await StartAsync().ConfigureAwait(true);
		using HttpClient client = host.Client();

		for (int request = 0; request < 600; request++)
		{
			await FromAsync(client, $"192.0.2.{1 + (request % 20)}").ConfigureAwait(true);
		}

		Assert.Equal(HttpStatusCode.OK, await FromAsync(client, "198.51.100.1").ConfigureAwait(true));
		OpsRotaPlusApiOptions defaults = new();
		Assert.Equal((30, 6000), (defaults.AcknowledgeRequestsPerAddressPerMinute, defaults.AcknowledgeRequestsPerMinute));
	}

	// Instrumentation writes the path, and so the token, into the request's activity before the route runs.
	[Fact]
	public async Task TheToken_IsInNoLogOfThisLibraryNoActivityTagAndNoAnswer()
	{
		using ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == "Microsoft.AspNetCore",
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
		};
		ActivitySource.AddActivityListener(listener);
		List<Activity> activities = [];
		using ApiHost host = await StartAsync(configureApp: app => app.Use(async (context, next) =>
		{
			Activity activity = Activity.Current!;
			activities.Add(activity);

			foreach (string tag in _pathTags)
			{
				activity.SetTag(tag, context.Request.Path.Value);
			}

			await next(context).ConfigureAwait(false);
		})).ConfigureAwait(true);
		using HttpClient client = host.Client();
		List<string> pages = [(await SendAsync(client, HttpMethod.Get, Path).ConfigureAwait(true)).Page];

		_tokens.ConsumeFailure = new InvalidOperationException("the store is away");
		pages.Add((await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true)).Page);
		_tokens.FindFailure = new InvalidOperationException("the store is away");
		pages.Add((await SendAsync(client, HttpMethod.Post, Path).ConfigureAwait(true)).Page);

		Assert.All(pages, page => Assert.DoesNotContain(_tokens.Token, page, StringComparison.Ordinal));
		Assert.Equal(3, activities.Count);
		Assert.All(
			activities.SelectMany(static activity => activity.TagObjects),
			tag => Assert.DoesNotContain(_tokens.Token, Convert.ToString(tag.Value, CultureInfo.InvariantCulture)!, StringComparison.Ordinal));
		Assert.All(activities, activity => Assert.DoesNotContain(_tokens.Token, activity.DisplayName, StringComparison.Ordinal));

		// The server's own request logs hold the path; keeping them out is the host's part.
		Assert.All(
			_logs.Entries.Where(static entry => !entry.Category.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)),
			entry => Assert.DoesNotContain(_tokens.Token, entry.Text, StringComparison.Ordinal));
	}

	private static void AssertProtected(HttpResponseMessage response)
	{
		Assert.True(response.Headers.CacheControl!.NoStore);
		Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
		Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
		string policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
		Assert.Contains("default-src 'none'", policy, StringComparison.Ordinal);
		Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
		Assert.Contains("form-action 'self'", policy, StringComparison.Ordinal);
	}

	private static async Task<(HttpStatusCode Code, string Page)> SendAsync(HttpClient client, HttpMethod method, string path)
	{
		using HttpRequestMessage request = new(method, path);
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
	}

	private async Task<HttpStatusCode> FromAsync(HttpClient client, string address)
	{
		using HttpRequestMessage request = new(HttpMethod.Get, Path);
		request.Headers.Add("X-Test-Address", address);
		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return response.StatusCode;
	}

	private Task<ApiHost> StartAsync(OpsRotaPlusApiOptions? options = null, Action<WebApplication>? configureApp = null)
		=> ApiHost.StartAsync(
			options,
			builder =>
			{
				builder.Logging.AddProvider(_logs).SetMinimumLevel(LogLevel.Trace);
				builder.Services
					.AddSingleton<IOpsRotaPlusAcknowledgeTokenStore>(_tokens)
					.AddSingleton(_service.Instance)
					.AddSingleton(_data.Instance);
			},
			app =>
			{
				app.Use(static (context, next) =>
				{
					if (context.Request.Headers.TryGetValue("X-Test-Address", out Microsoft.Extensions.Primitives.StringValues address))
					{
						context.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
					}

					return next(context);
				});
				configureApp?.Invoke(app);
			});
}
