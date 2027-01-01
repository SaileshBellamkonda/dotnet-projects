// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;

using GoldBull.LogMgmt.Api.Export;
using GoldBull.LogMgmt.Api.Security;
using GoldBull.LogMgmt.Export;

using Microsoft.Extensions.Hosting.Internal;

namespace GoldBull.LogMgmt.Api;

/// <summary>The edges of the options, the caller's name, the export cursor and the export and hold routes.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogApiBoundaryTests
{
	private const string EXPORT_SCOPES = LogMgmtApiPolicyNames.READ + " " + LogMgmtApiPolicyNames.EXPORT;

	private const string HOLD_SCOPES = LogMgmtApiPolicyNames.READ + " " + LogMgmtApiPolicyNames.HOLDS;

	private static readonly Uri _exports = new("logmgmt/v1/exports", UriKind.Relative);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static LogExportRequest Request => new() { Destination = "siem", ReceivedFrom = LogApiHost.Start, ReceivedTo = LogApiHost.Start.AddDays(1) };

	[Theory]
	[InlineData("name-blank")]
	[InlineData("name-long")]
	[InlineData("url-relative")]
	[InlineData("grace")]
	[InlineData("batches")]
	[InlineData("time-limit")]
	[InlineData("request-timeout")]
	[InlineData("range")]
	public void Add_ABoundOutsideItsRange_IsRefused(string bound)
	{
		LogMgmtApiOptions options = new();
		LogExportDestination destination = new() { Url = new Uri("https://collector.example/v1/logs") };
		options.Exports.Destinations["siem"] = destination;
		switch (bound)
		{
			case "name-blank":
				options.Exports.Destinations[" "] = destination;
				break;
			case "name-long":
				options.Exports.Destinations[new string('a', 256)] = destination;
				break;
			case "url-relative":
				destination.Url = new Uri("/v1/logs", UriKind.Relative);
				break;
			case "grace":
				options.Exports.GracePeriod = TimeSpan.FromTicks(-1);
				break;
			case "batches":
				options.Exports.MaximumBatches = 0;
				break;
			case "time-limit":
				options.Exports.TimeLimit = TimeSpan.Zero;
				break;
			case "request-timeout":
				options.Exports.RequestTimeout = TimeSpan.Zero;
				break;
			default:
				options.MaximumRange = TimeSpan.Zero;
				break;
		}

		Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddLogMgmtApi(options, Environment()));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Add_WithADestination_BuildsTheExporterWithOrWithoutAClock(bool clock)
	{
		LogMgmtApiOptions options = new();
		options.Exports.Destinations["siem"] = new LogExportDestination { Url = new Uri("http://collector.example/v1/logs"), AllowInsecureHttp = true };
		ServiceCollection services = new();
		if (clock)
		{
			services.AddSingleton(TimeProvider.System);
		}

		services.AddLogMgmtApi(options, Environment());
		using ServiceProvider provider = services.BuildServiceProvider();

		ILogExporter exporter = provider.GetRequiredService<ILogExporter>();
		using HttpClient http = provider.GetRequiredService<IHttpClientFactory>().CreateClient(OtlpLogExporter.HTTP_CLIENT);

		Assert.True(exporter.HasDestination("siem"));
		Assert.False(exporter.HasDestination("elsewhere"));
		Assert.NotNull(http);
	}

	[Theory]
	[InlineData("sub")]
	[InlineData(ClaimTypes.NameIdentifier)]
	[InlineData(ClaimTypes.Name)]
	[InlineData("client_id")]
	[InlineData("appid")]
	[InlineData("azp")]
	public void Name_TakesEachClaimThatNamesACaller(string claimType)
		=> Assert.Equal("svc", LogActor.Name(Caller(new Claim(claimType, "svc"))));

	[Fact]
	public void Name_WithNothingToRecord_IsNullAndALongOneIsShortened()
	{
		Assert.Null(LogActor.Name(Caller(new Claim("sub", " "))));

		string first = LogActor.Name(Caller(new Claim("sub", new string('a', 300))))!;
		string second = LogActor.Name(Caller(new Claim("sub", new string('a', 299) + "b")))!;

		Assert.Equal(255, first.Length);
		Assert.NotEqual(first, second);
	}

	[Theory]
	[InlineData("")]
	[InlineData("only-one-part")]
	[InlineData("binding|1|00000000000000000000000000000001")]
	public void Cursor_ThatWasNotMadeForTheRequest_IsRefused(string text)
		=> Assert.False(LogExportCursor.TryDecode(Request, System.Buffers.Text.Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text)), out _, out _));

	[Theory]
	[InlineData("not base64 !")]
	[InlineData(null)]
	public void Cursor_ThatIsNotBase64OrTooLong_IsRefused(string? cursor)
		=> Assert.False(LogExportCursor.TryDecode(Request, cursor ?? new string('a', 201), out _, out _));

	[Theory]
	[InlineData("x", "00000000000000000000000000000001")]
	[InlineData("9223372036854775807", "00000000000000000000000000000001")]
	[InlineData("1", "not-a-guid")]
	public void Cursor_WithABrokenPart_IsRefused(string ticks, string id)
	{
		LogExportRequest request = Request with { ApplicationIds = [LogApiHost.SecondApplication, LogApiHost.FirstApplication] };
		string made = LogExportCursor.Encode(request, LogApiHost.Start, Guid.Empty);
		string binding = Encoding.UTF8.GetString(System.Buffers.Text.Base64Url.DecodeFromChars(made)).Split('|')[0];
		string broken = System.Buffers.Text.Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{binding}|{ticks}|{id}"));

		Assert.True(LogExportCursor.TryDecode(request, made, out DateTimeOffset receivedAt, out _));
		Assert.Equal(LogApiHost.Start, receivedAt);
		Assert.False(LogExportCursor.TryDecode(request, broken, out _, out _));
	}

	[Fact]
	public void Exception_KeepsItsMessageAndCause()
	{
		InvalidOperationException cause = new("cause");

		Assert.NotEmpty(new LogExportException().Message);
		Assert.Equal("m", new LogExportException("m").Message);
		Assert.Same(cause, new LogExportException("m", cause).InnerException);
	}

	[Fact]
	public async Task Export_WithNothingInTheWindow_IsCompleteAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(registerExport: true).ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client("alice", EXPORT_SCOPES, LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			_exports, Request with { ApplicationIds = [LogApiHost.FirstApplication, LogApiHost.SecondApplication] }, Token).ConfigureAwait(true);
		LogExportResponse? body = await response.Content.ReadFromJsonAsync<LogExportResponse>(Token).ConfigureAwait(true);

		Assert.Equal((0, false), (body!.Sent, body.More));
		Assert.Equal([LogApiHost.FirstApplication], Assert.Single(host.Exports.Queries).ApplicationIds!);
	}

	[Fact]
	public async Task Export_WithTooManyApplications_IsRefusedAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(registerExport: true).ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client("alice", EXPORT_SCOPES, LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			_exports, Request with { ApplicationIds = [.. Enumerable.Range(0, 1001).Select(static _ => Guid.NewGuid())] }, Token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	[Fact]
	public async Task Export_ByACallerWithoutAName_IsForbiddenAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(registerExport: true).ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(LogApiHost.NO_NAME, EXPORT_SCOPES, LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync(_exports, Request, Token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(host.Audits.Audits);
	}

	[Fact]
	public async Task Export_WhoseCountCannotBeRecorded_SaysSoAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(registerExport: true).ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		host.Audits.FailsAfter = 1;
		using HttpClient client = host.Client("alice", EXPORT_SCOPES, LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync(_exports, Request, Token).ConfigureAwait(true);
		LogExportResponse? body = await response.Content.ReadFromJsonAsync<LogExportResponse>(Token).ConfigureAwait(true);

		Assert.Equal("The count of the export could not be recorded in the query audit.", body!.Failure);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Holds_ByACallerWithoutAName_AreForbiddenAsync(bool release)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(LogApiHost.NO_NAME, HOLD_SCOPES);
		string route = release ? $"logmgmt/v1/holds/{Guid.NewGuid()}/release" : "logmgmt/v1/holds";

		using HttpResponseMessage response = await client.PostAsJsonAsync(new Uri(route, UriKind.Relative), new { reason = "x" }, Token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(host.Retention.Holds);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	public async Task Search_WithAPropertyThatIsTooLong_IsRefusedAsync(bool longKey, bool longValue)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);
		string tooLong = new('a', 5000);
		Dictionary<string, string> properties = new() { [longKey ? tooLong : "Host"] = longValue ? tooLong : "web" };

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			new Uri("logmgmt/v1/logs/search", UriKind.Relative), new { from = LogApiHost.Start, to = LogApiHost.Start.AddDays(1), properties }, Token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
	}

	// Without the right to see hidden values a text search reads and masks the entries itself.
	[Theory]
	[InlineData(1, true)]
	[InlineData(2, false)]
	public async Task Search_MaskedText_SaysWhetherAnotherPageFollowsAsync(int pageSize, bool more)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposal = host.ConfigureAwait(true);
		host.Add("disk one", 1);
		host.Add("disk two", 2);
		using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

		using HttpResponseMessage response = await client.PostAsJsonAsync(
			new Uri("logmgmt/v1/logs/search", UriKind.Relative),
			new { from = LogApiHost.Start, to = LogApiHost.Start.AddDays(1), text = "disk", pageSize }, Token).ConfigureAwait(true);
		LogPageResponse? page = await response.Content.ReadFromJsonAsync<LogPageResponse>(Token).ConfigureAwait(true);

		Assert.Equal((pageSize, more), (page!.Entries.Count, page.NextCursor is not null));
	}

	private static HostingEnvironment Environment() => new() { EnvironmentName = Environments.Production };

	private static ClaimsPrincipal Caller(Claim claim) => new(new ClaimsIdentity([claim], "Test"));
}
