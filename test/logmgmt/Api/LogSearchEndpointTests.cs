// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace GoldBull.LogMgmt.Api;

/// <summary>
/// The search and read routes over fake stores: what they refuse, restrict, redact and audit. Where patterns are
/// configured, a caller without the sensitive right must learn nothing about masked text from a response.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogSearchEndpointTests
{
	private const string SENSITIVE = "logmgmt.read logmgmt.read.sensitive";

	private static readonly DateTimeOffset s_from = LogApiHost.Start;

	private static readonly DateTimeOffset s_to = LogApiHost.Start.AddDays(1);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("first,second", "first", "mine")]
	[InlineData("second", "first", "")]
	[InlineData(null, "first", "mine")]
	[InlineData("second", "all", "theirs")]
	[InlineData(null, "all", "theirs,mine")]
	public async Task Search_Applications_AreThoseAskedForAndAllowedAsync(string? requested, string allowed, string expected)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("mine", 1);
			host.Add("theirs", 2, application: LogApiHost.SecondApplication);
			using HttpClient client = host.Client();
			if (allowed == "all")
			{
				client.DefaultRequestHeaders.Remove(LogApiHost.APPLICATIONS_HEADER);
				client.DefaultRequestHeaders.Add(LogApiHost.APPLICATIONS_HEADER, "all");
			}
			else
			{
				client.DefaultRequestHeaders.Remove(LogApiHost.APPLICATIONS_HEADER);
				client.DefaultRequestHeaders.Add(LogApiHost.APPLICATIONS_HEADER, LogApiHost.FirstApplication.ToString());
			}

			Guid[]? applicationIds = requested?.Split(',')
				.Select(static name => name == "first" ? LogApiHost.FirstApplication : LogApiHost.SecondApplication)
				.ToArray();

			(HttpStatusCode status, JsonElement body) = await SearchAsync(client, new { from = s_from, to = s_to, applicationIds }).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, status);
			Assert.Equal(expected, string.Join(',', Messages(body)));
		}
	}

	[Fact]
	public async Task Search_Request_GivesEveryFilterToTheStoreAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(WithoutMaskedKeys).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			(HttpStatusCode status, _) = await SearchAsync(client, new
			{
				from = s_from,
				to = s_to,
				minimumLevel = "Error",
				traceId = "t",
				spanId = "s",
				text = "disk",
				properties = new Dictionary<string, string> { ["host"] = "web-1" },
				hasException = true,
				pageSize = 7,
			}).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, status);
			LogQuery query = Assert.Single(host.Repository.Queries);
			Assert.Equal(
				((DateTimeOffset?)s_from, (DateTimeOffset?)s_to, "Error", "t", "s", "disk", (bool?)true, 7, false),
				(query.From, query.To, query.MinimumLevel, query.TraceId, query.SpanId, query.Text, query.HasException, query.PageSize, query.SearchExceptionText));
			Assert.Equal("web-1", query.Properties["host"]);
		}
	}

	[Theory]
	[InlineData("""{}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z"}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-04-01T00:00:01Z"}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","pageSize":501}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","minimumLevel":"loud"}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","cursor":"nonsense"}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","properties":{"a":null}}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","text":"LONG"}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","traceId":"LONG"}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","spanId":"LONG"}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","properties":{"a":"LONG"}}""")]
	[InlineData("""{"from":"2026-03-01T00:00:00Z","to":"2026-03-02T00:00:00Z","applicationIds":MANY}""")]
	public async Task Search_InvalidRequest_IsRefusedWithoutReadingAsync(string body)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);
			ArgumentNullException.ThrowIfNull(body);
			string json = body
				.Replace("LONG", new string('a', 1001), StringComparison.Ordinal)
				.Replace("MANY", JsonSerializer.Serialize(Enumerable.Range(0, 1001).Select(static _ => Guid.NewGuid())), StringComparison.Ordinal);
			using StringContent content = new(json, Encoding.UTF8, "application/json");

			using HttpResponseMessage response = await client.PostAsync(Relative("logmgmt/v1/logs/search"), content, Token).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
			Assert.Empty(host.Repository.Queries);
		}
	}

	[Fact]
	public async Task Search_ExceptionText_IsSearchedAndShownOnlyWithTheRightAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("request failed", 1, "TimeoutException", properties: ("password", "hunter2"));
			using HttpClient reader = host.Client(applications: LogApiHost.FirstApplication);
			using HttpClient sensitive = host.Client(scopes: SENSITIVE, applications: LogApiHost.FirstApplication);
			var search = new { from = s_from, to = s_to, text = "TimeoutException" };

			(_, JsonElement hidden) = await SearchAsync(reader, search).ConfigureAwait(true);
			(_, JsonElement shown) = await SearchAsync(sensitive, search).ConfigureAwait(true);
			(_, JsonElement all) = await SearchAsync(reader, new { from = s_from, to = s_to }).ConfigureAwait(true);

			Assert.Empty(Messages(hidden));
			Assert.Equal("TimeoutException", Assert.Single(shown.GetProperty("entries").EnumerateArray()).GetProperty("exception").GetString());
			JsonElement entry = Assert.Single(all.GetProperty("entries").EnumerateArray());
			Assert.False(entry.TryGetProperty("exception", out _));
			Assert.Equal("***", entry.GetProperty("properties").GetProperty("password").GetString());
		}
	}

	[Theory]
	[InlineData("password")]
	[InlineData("PASSWORD")]
	[InlineData("Api_Key")]
	public async Task Search_FilterOnAMaskedKey_IsRefusedWithoutTheRightAsync(string key)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient reader = host.Client(applications: LogApiHost.FirstApplication);
			using HttpClient sensitive = host.Client(scopes: SENSITIVE, applications: LogApiHost.FirstApplication);
			var search = new { from = s_from, to = s_to, properties = new Dictionary<string, string> { [key] = "hunter2" } };

			(HttpStatusCode refused, _) = await SearchAsync(reader, search).ConfigureAwait(true);
			Assert.Empty(host.Repository.Queries);
			(HttpStatusCode allowed, _) = await SearchAsync(sensitive, search).ConfigureAwait(true);

			Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.OK), (refused, allowed));
		}
	}

	[Fact]
	public async Task Search_AndRead_AreAuditedWithTheCallerAndTheFilterAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			LogRecord record = host.Add("disk full", 1);
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			await SearchAsync(client, new { from = s_from, to = s_to, text = "disk" }).ConfigureAwait(true);
			using HttpResponseMessage read = await client.GetAsync(ReadUri(record), Token).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, read.StatusCode);
			Assert.Equal("no-store", read.Headers.CacheControl?.ToString());
			Assert.Equal([("alice", 1), ("alice", 1)], host.Audits.Audits.Select(static audit => (audit.Actor, audit.RowCount)));
			using JsonDocument search = JsonDocument.Parse(host.Audits.Audits[0].Filter);
			Assert.Equal("disk", search.RootElement.GetProperty("text").GetString());
			Assert.Equal(LogApiHost.FirstApplication, search.RootElement.GetProperty("applicationIds")[0].GetGuid());
			using JsonDocument single = JsonDocument.Parse(host.Audits.Audits[1].Filter);
			Assert.Equal(record.Id, single.RootElement.GetProperty("id").GetGuid());
		}
	}

	// The database keeps 255 characters of a caller, so a longer name is shortened in a way that keeps callers apart.
	[Fact]
	public async Task Search_CallerWithALongName_IsAuditedWithinTheLimitAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient first = host.Client(new string('a', 300) + "1");
			using HttpClient second = host.Client(new string('a', 300) + "2");

			await SearchAsync(first, new { from = s_from, to = s_to }).ConfigureAwait(true);
			await SearchAsync(second, new { from = s_from, to = s_to }).ConfigureAwait(true);

			Assert.All(host.Audits.Audits, static audit => Assert.Equal(255, audit.Actor.Length));
			Assert.NotEqual(host.Audits.Audits[0].Actor, host.Audits.Audits[1].Actor);
		}
	}

	[Fact]
	public async Task Search_CallerThatCannotBeNamed_IsRefusedAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("disk full", 1);
			using HttpClient client = host.Client(subject: " ", applications: LogApiHost.FirstApplication);

			(HttpStatusCode status, _) = await SearchAsync(client, new { from = s_from, to = s_to }).ConfigureAwait(true);

			using HttpResponseMessage read = await client.GetAsync(ReadUri(host.Repository.Records[0]), Token).ConfigureAwait(true);

			Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (status, read.StatusCode));
			Assert.Empty(host.Repository.Queries);
			Assert.Empty(host.Audits.Audits);
		}
	}

	[Fact]
	public async Task SearchAndRead_FailingAudit_ReturnNoEntryAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			LogRecord record = host.Add("disk full", 1);
			host.Audits.Fails = true;
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			using HttpResponseMessage search = await client.PostAsJsonAsync(Relative("logmgmt/v1/logs/search"), new { from = s_from, to = s_to }, Token).ConfigureAwait(true);
			using HttpResponseMessage read = await client.GetAsync(ReadUri(record), Token).ConfigureAwait(true);

			foreach (HttpResponseMessage response in new[] { search, read })
			{
				Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
				Assert.DoesNotContain("disk full", await response.Content.ReadAsStringAsync(Token).ConfigureAwait(true), StringComparison.Ordinal);
			}
		}
	}

	[Fact]
	public async Task Read_EntryOfAnotherApplication_IsNotFoundAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			LogRecord theirs = host.Add("theirs", 1, application: LogApiHost.SecondApplication);
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			using HttpResponseMessage other = await client.GetAsync(ReadUri(theirs), Token).ConfigureAwait(true);
			using HttpResponseMessage unknown = await client.GetAsync(ReadUri(theirs with { Id = Guid.NewGuid() }), Token).ConfigureAwait(true);
			using HttpResponseMessage noTime = await client.GetAsync(Relative($"logmgmt/v1/logs/{theirs.Id}"), Token).ConfigureAwait(true);

			Assert.Equal(
				(HttpStatusCode.NotFound, HttpStatusCode.NotFound, HttpStatusCode.BadRequest),
				(other.StatusCode, unknown.StatusCode, noTime.StatusCode));
			Assert.DoesNotContain("theirs", await other.Content.ReadAsStringAsync(Token).ConfigureAwait(true), StringComparison.Ordinal);
			Assert.All(host.Audits.Audits, static audit => Assert.Equal(0, audit.RowCount));
		}
	}

	[Fact]
	public async Task Search_CursorOfAnotherCallersSearch_IsRefusedAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("one", 1);
			host.Add("two", 2);
			using HttpClient first = host.Client(applications: LogApiHost.FirstApplication);
			using HttpClient other = host.Client("bob", applications: LogApiHost.SecondApplication);
			(_, JsonElement page) = await SearchAsync(first, new { from = s_from, to = s_to, pageSize = 1 }).ConfigureAwait(true);
			string cursor = page.GetProperty("nextCursor").GetString()!;

			(HttpStatusCode refused, _) = await SearchAsync(other, new { from = s_from, to = s_to, pageSize = 1, cursor }).ConfigureAwait(true);
			(_, JsonElement next) = await SearchAsync(first, new { from = s_from, to = s_to, pageSize = 1, cursor }).ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.BadRequest, refused);
			Assert.Equal(["one"], Messages(next));
			Assert.False(next.TryGetProperty("nextCursor", out _));
		}
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public async Task Search_TextWithoutARedactionOfMessages_UsesTheIndexAsync(bool patterns, bool sensitive)
	{
		LogApiHost host = await LogApiHost.StartAsync(patterns ? WithPattern : WithoutMaskedKeys).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient client = host.Client(scopes: sensitive ? SENSITIVE : "logmgmt.read", applications: LogApiHost.FirstApplication);

			await SearchAsync(client, new { from = s_from, to = s_to, text = "disk" }).ConfigureAwait(true);

			Assert.Equal("disk", Assert.Single(host.Repository.Queries).Text);
		}
	}

	[Theory]
	[InlineData("4711", "9999")]
	[InlineData("card=4711", "card=9999")]
	public async Task Search_WordInsideAMaskedPart_GivesWhatAWordThatDoesNotExistGivesAsync(string masked, string absent)
	{
		LogApiHost host = await LogApiHost.StartAsync(WithPattern).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("paid card=4711 ok", 1);
			host.Add("paid cash ok", 2);
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			(HttpStatusCode firstStatus, string first) = await SearchRawAsync(client, new { from = s_from, to = s_to, text = masked }).ConfigureAwait(true);
			(HttpStatusCode secondStatus, string second) = await SearchRawAsync(client, new { from = s_from, to = s_to, text = absent }).ConfigureAwait(true);

			Assert.Equal((HttpStatusCode.OK, """{"entries":[]}"""), (firstStatus, first));
			Assert.Equal((firstStatus, first), (secondStatus, second));
			Assert.All(host.Repository.Queries, static query => Assert.Null(query.Text));
		}
	}

	[Fact]
	public async Task Search_WordOutsideTheMaskedParts_IsFoundRedactedAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(WithPattern).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("paid card=4711 ok", 1);
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			(_, JsonElement body) = await SearchAsync(client, new { from = s_from, to = s_to, text = "paid" }).ConfigureAwait(true);

			Assert.Equal(["paid *** ok"], Messages(body));
			Assert.Equal(1, Assert.Single(host.Audits.Audits).RowCount);
		}
	}

	[Fact]
	public async Task Search_RedactedPagesAcrossBatches_ReturnEveryMatchOnceAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(WithPattern).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			// Every third of 1500 entries matches: more than one batch of candidates for one page.
			for (int second = 0; second < 1500; second++)
			{
				host.Add(second % 3 == 0 ? $"wanted {second}" : $"other {second}", second);
			}

			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);
			List<string> found = [];
			string? cursor = null;
			int pages = 0;
			do
			{
				(_, JsonElement body) = await SearchAsync(client, new { from = s_from, to = s_to, text = "wanted", pageSize = 200, cursor }).ConfigureAwait(true);
				found.AddRange(Messages(body));
				cursor = body.TryGetProperty("nextCursor", out JsonElement next) ? next.GetString() : null;
				pages++;
			}
			while (cursor is not null && pages < 20);

			Assert.Equal(3, pages);
			Assert.Equal(Enumerable.Range(0, 500).Select(static i => $"wanted {(499 - i) * 3}"), found);
		}
	}

	[Fact]
	public async Task Search_NoFullPageInFiveThousandCandidates_GivesAShortPageAndACursorAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync(WithPattern).ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("wanted old", 0);
			for (int second = 1; second <= 5000; second++)
			{
				host.Add("other", second);
			}

			host.Add("wanted new", 5001);
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			(_, JsonElement first) = await SearchAsync(client, new { from = s_from, to = s_to, text = "wanted" }).ConfigureAwait(true);
			int examined = host.Repository.Queries.Sum(static query => query.PageSize);
			string cursor = first.GetProperty("nextCursor").GetString()!;
			(_, JsonElement later) = await SearchAsync(client, new { from = s_from, to = s_to, text = "wanted", cursor }).ConfigureAwait(true);

			Assert.Equal(["wanted new"], Messages(first));
			Assert.Equal(5000, examined);
			Assert.Equal(["wanted old"], Messages(later));
			Assert.False(later.TryGetProperty("nextCursor", out _));
		}
	}

	[Fact]
	public async Task Search_StoresThatDifferOnlyInMaskedText_GiveTheSameResponsesAsync()
	{
		List<string>[] responses = [[], []];
		for (int store = 0; store < 2; store++)
		{
			LogApiHost host = await LogApiHost.StartAsync(WithPattern).ConfigureAwait(true);
			await using (host.ConfigureAwait(true))
			{
				for (int second = 0; second < 6; second++)
				{
					host.Add($"paid card={(store == 0 ? 1000 + second : 2000)} ok", second, store == 0 ? "A" : "B", properties: ("token", store == 0 ? "x" : "y"));
				}

				using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);
				foreach (string text in new[] { "paid", "1001", "2000", "A", "-paid" })
				{
					(HttpStatusCode status, string body) = await SearchRawAsync(client, new { from = s_from, to = s_to, text, pageSize = 2 }).ConfigureAwait(true);
					responses[store].Add($"{status} {body}");
				}
			}
		}

		Assert.Equal(responses[0], responses[1]);
		Assert.Contains("nextCursor", responses[0][0], StringComparison.Ordinal);
	}

	[Fact]
	public async Task Search_DefaultOptions_TellNothingAboutAMaskedValueAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("login with hunter2 failed", 1, properties: ("password", "hunter2"));
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);

			(_, string secret) = await SearchRawAsync(client, new { from = s_from, to = s_to, text = "hunter2" }).ConfigureAwait(true);
			(_, string absent) = await SearchRawAsync(client, new { from = s_from, to = s_to, text = "hunter9" }).ConfigureAwait(true);
			(_, JsonElement found) = await SearchAsync(client, new { from = s_from, to = s_to, text = "login" }).ConfigureAwait(true);

			Assert.Equal(absent, secret);
			Assert.Equal(["login with *** failed"], Messages(found));
		}
	}

	[Fact]
	public async Task Audit_FilterOnAMaskedKey_HoldsNeitherTheValueNorACursorBuiltFromItAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			host.Add("one", 1, properties: [("Password", "hunter2"), ("host", "web-1")]);
			host.Add("two", 2, properties: [("Password", "hunter2"), ("host", "web-1")]);
			using HttpClient client = host.Client(scopes: SENSITIVE, applications: LogApiHost.FirstApplication);
			Dictionary<string, string> properties = new() { ["Password"] = "hunter2", ["host"] = "web-1" };
			(_, JsonElement page) = await SearchAsync(client, new { from = s_from, to = s_to, properties, pageSize = 1 }).ConfigureAwait(true);
			string cursor = page.GetProperty("nextCursor").GetString()!;

			await SearchAsync(client, new { from = s_from, to = s_to, properties, pageSize = 1, cursor }).ConfigureAwait(true);

			Assert.All(host.Audits.Audits, audit =>
			{
				Assert.DoesNotContain("hunter2", audit.Filter, StringComparison.Ordinal);
				Assert.DoesNotContain(cursor, audit.Filter, StringComparison.Ordinal);
				using JsonDocument filter = JsonDocument.Parse(audit.Filter);
				Assert.Equal("***", filter.RootElement.GetProperty("properties").GetProperty("Password").GetString());
				Assert.Equal("web-1", filter.RootElement.GetProperty("properties").GetProperty("host").GetString());
			});
			using JsonDocument second = JsonDocument.Parse(host.Audits.Audits[1].Filter);
			Assert.Equal("***", second.RootElement.GetProperty("cursor").GetString());
		}
	}

	[Fact]
	public async Task Audit_ApplicationsAskedFor_AreKeptEvenWhenNotAllowedAsync()
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			using HttpClient client = host.Client(applications: LogApiHost.FirstApplication);
			Guid[] applicationIds = [LogApiHost.SecondApplication, LogApiHost.FirstApplication];

			await SearchAsync(client, new { from = s_from, to = s_to, applicationIds }).ConfigureAwait(true);

			using JsonDocument filter = JsonDocument.Parse(Assert.Single(host.Audits.Audits).Filter);
			Assert.Equal(applicationIds, filter.RootElement.GetProperty("applicationIds").EnumerateArray().Select(static id => id.GetGuid()));
			Assert.Equal([LogApiHost.FirstApplication], Assert.Single(host.Repository.Queries).ApplicationIds);
		}
	}

	[Theory]
	[InlineData("logmgmt.read", true)]
	[InlineData(SENSITIVE, false)]
	public async Task SearchAndRead_Exceptions_AreReadFromTheStoreOnlyWithTheRightAsync(string scopes, bool excluded)
	{
		LogApiHost host = await LogApiHost.StartAsync().ConfigureAwait(true);
		await using (host.ConfigureAwait(true))
		{
			LogRecord record = host.Add("disk full", 1, "IOException");
			using HttpClient client = host.Client(scopes: scopes, applications: LogApiHost.FirstApplication);

			await SearchAsync(client, new { from = s_from, to = s_to }).ConfigureAwait(true);
			await SearchAsync(client, new { from = s_from, to = s_to, text = "disk" }).ConfigureAwait(true);
			using HttpResponseMessage read = await client.GetAsync(ReadUri(record), Token).ConfigureAwait(true);

			Assert.All(host.Repository.Queries, query => Assert.Equal(excluded, query.ExcludeException));
			Assert.Equal([excluded], host.Repository.ReadsWithoutException);
		}
	}

	private static void WithoutMaskedKeys(LogMgmtApiOptions options) => options.Redaction.MaskedPropertyKeys.Clear();

	private static void WithPattern(LogMgmtApiOptions options) => options.Redaction.Patterns.Add("card=\\d+");

	private static Uri ReadUri(LogRecord record)
		=> Relative($"logmgmt/v1/logs/{record.Id}?timestamp={Uri.EscapeDataString(record.Timestamp.ToString("O", CultureInfo.InvariantCulture))}");

	private static Uri Relative(string uri) => new(uri, UriKind.Relative);

	private static string[] Messages(JsonElement page)
		=> [.. page.GetProperty("entries").EnumerateArray().Select(static entry => entry.GetProperty("message").GetString()!)];

	private static async Task<(HttpStatusCode Status, string Body)> SearchRawAsync(HttpClient client, object search)
	{
		using HttpResponseMessage response = await client.PostAsJsonAsync(Relative("logmgmt/v1/logs/search"), search, Token).ConfigureAwait(true);

		return (response.StatusCode, await response.Content.ReadAsStringAsync(Token).ConfigureAwait(true));
	}

	private static async Task<(HttpStatusCode Status, JsonElement Body)> SearchAsync(HttpClient client, object search)
	{
		(HttpStatusCode status, string body) = await SearchRawAsync(client, search).ConfigureAwait(true);

		return (status, status == HttpStatusCode.OK ? JsonElement.Parse(body) : default);
	}
}
