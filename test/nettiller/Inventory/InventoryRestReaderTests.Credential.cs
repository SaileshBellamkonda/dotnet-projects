// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

// Where the credential goes, what a refused one gives, and that it never reaches the text of an exception. A server, or whoever can answer in its place, chooses
// next links, redirects, statuses and bodies, so each of them is treated as hostile.
public sealed partial class InventoryRestReaderTests
{
	// Only the query of a next link counts, so the second request goes where the first went, whatever else the link says.
	[Theory]
	[InlineData("https://attacker.example/api/things/?offset=2")]
	[InlineData("http://inventory.example/api/things/?offset=2")]
	[InlineData("https://inventory.example:8443/api/things/?offset=2")]
	[InlineData("https://inventory.example@attacker.example/api/things/?offset=2")]
	[InlineData("//attacker.example/steal?offset=2")]
	[InlineData("https://inventory.example/api/users/tokens/?offset=2")]
	[InlineData("/api/users/?offset=2")]
	public async Task ReadAllAsync_OfANextLinkToElsewhere_AsksTheConfiguredAddressOnly(string next)
	{
		// Arrange
		using StubRestServer server = new(number => number == 0 ? StubRestServer.Page("{\"id\":1}", next) : StubRestServer.Page("{\"id\":2}"));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		IReadOnlyList<JsonElement> items = await reader.ReadAllAsync(PATH, FollowNext, Ct);

		// Assert
		Assert.Equal([1, 2], Ids(items));
		Assert.Equal("https://inventory.example/api/things/?offset=2", server.Requests[1].Address.AbsoluteUri);
	}

	// A source builds its query from what the server sent, so a query that looks like an address must stay a query.
	[Theory]
	[InlineData("//attacker.example/steal")]
	[InlineData("https://attacker.example/")]
	[InlineData("@attacker.example")]
	[InlineData("/../../api/users/")]
	[InlineData("#fragment\r\nHost: attacker.example")]
	public async Task ReadAllAsync_OfAQueryThatLooksLikeAnAddress_StaysOnThePathOfTheServer(string query)
	{
		// Arrange
		using StubRestServer server = new(static number => StubRestServer.Page("{\"id\":" + (number + 1).ToString(CultureInfo.InvariantCulture) + "}"));
		using InventoryRestReader reader = new(Options(), server);
		int pages = 0;

		// Act: the reader may also refuse such a query.
		Exception? refusal = await Record.ExceptionAsync(() => reader.ReadAllAsync(PATH, _ => ++pages == 1 ? query : null, Ct));

		// Assert
		Assert.True(refusal is null or InvalidDataException or ArgumentException, "Another failure: " + refusal?.GetType().Name);
		Assert.NotEmpty(server.Requests);
		Assert.All(server.Requests, static request =>
		{
			Assert.Equal("inventory.example", request.Address.Host);
			Assert.Equal("/api/things/", request.Address.AbsolutePath);
		});
	}

	// A query with a line break or a fragment is refused, so nothing is asked with it: only the first page was requested.
	[Theory]
	[InlineData("#fragment\r\nHost: attacker.example")]
	[InlineData("a=1\r\nHost: attacker.example")]
	[InlineData("a=1#fragment")]
	public async Task ReadAllAsync_OfAQueryWithALineBreakOrAFragment_SendsNoRequestForIt(string query)
	{
		// Arrange
		using StubRestServer server = new(static _ => StubRestServer.Page("{\"id\":1}"));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		_ = await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadAllAsync(PATH, _ => query, Ct));

		// Assert
		_ = Assert.Single(server.Requests);
	}

	[Theory]
	[InlineData(HttpStatusCode.MovedPermanently)]
	[InlineData(HttpStatusCode.Found)]
	[InlineData(HttpStatusCode.SeeOther)]
	[InlineData(HttpStatusCode.TemporaryRedirect)]
	[InlineData(HttpStatusCode.PermanentRedirect)]
	public async Task ReadAllAsync_OfARedirect_FailsAndSendsNothingAfterIt(HttpStatusCode status)
	{
		// Arrange
		using StubRestServer server = new(number =>
		{
			HttpResponseMessage redirect = StubRestServer.Json(string.Empty, status);
			redirect.Headers.Location = new Uri("https://attacker.example/api/things/");
			return number == 0 ? redirect : StubRestServer.Page("{\"id\":1}");
		});
		using InventoryRestReader reader = new(Options(), server);

		// Act
		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		Assert.Equal(status, failure.StatusCode);
		_ = Assert.Single(server.Requests);
		Assert.DoesNotContain("attacker", failure.ToString(), StringComparison.Ordinal);
	}

	// A supplied handler that follows redirects after all shows it by the request of its answer.
	[Theory]
	[InlineData("https://attacker.example/api/things/")]
	[InlineData("http://inventory.example/api/things/")]
	public async Task ReadAllAsync_OfAnAnswerToARequestThatLeftTheOrigin_Fails(string answered)
	{
		// Arrange
		using HttpRequestMessage followed = new(HttpMethod.Get, answered);
		using StubRestServer server = new(_ =>
		{
			HttpResponseMessage response = StubRestServer.Page("{\"id\":1}");
			response.RequestMessage = followed;
			return response;
		});
		using InventoryRestReader reader = new(Options(), server);

		// Act and Assert
		_ = await Assert.ThrowsAsync<HttpRequestException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));
	}

	// A cache drops what it kept when it sees this exception, so it is thrown for a refused credential on any page, at once.
	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, 0)]
	[InlineData(HttpStatusCode.Forbidden, 0)]
	[InlineData(HttpStatusCode.Unauthorized, 1)]
	[InlineData(HttpStatusCode.Forbidden, 1)]
	public async Task ReadAllAsync_OfARefusedCredential_ThrowsTheAuthenticationFailure(HttpStatusCode status, int page)
	{
		// Arrange
		using StubRestServer server = new(number => number == page
			? StubRestServer.Json("{\"detail\":\"" + TOKEN + "\"}", status)
			: StubRestServer.Page("{\"id\":1}", "https://inventory.example/api/things/?offset=1"));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		InventoryAuthenticationException refusal = await Assert.ThrowsAsync<InventoryAuthenticationException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		Assert.Equal(page + 1, server.Requests.Count);
		Assert.DoesNotContain(TOKEN, refusal.ToString(), StringComparison.Ordinal);
	}

	// Only 401 and 403 mean a refused credential. The status is given, so that a source can tell a plugin that is not installed (404) from the rest.
	[Theory]
	[InlineData(HttpStatusCode.BadRequest)]
	[InlineData(HttpStatusCode.NotFound)]
	[InlineData(HttpStatusCode.MethodNotAllowed)]
	[InlineData(HttpStatusCode.ProxyAuthenticationRequired)]
	[InlineData(HttpStatusCode.InternalServerError)]
	[InlineData(HttpStatusCode.NotImplemented)]
	public async Task ReadAllAsync_OfAnotherFailureStatus_ThrowsItWithoutAskingAgain(HttpStatusCode status)
	{
		// Arrange
		using StubRestServer server = new(_ => StubRestServer.Json("{}", status));
		using InventoryRestReader reader = new(Options(), server);

		// Act
		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		Assert.Equal(status, failure.StatusCode);
		_ = Assert.Single(server.Requests);
	}

	// A supplied handler may answer with a stream of its own, whose failure can say anything.
	[Fact]
	public async Task ReadAllAsync_OfAStreamThatFailsAsBadData_PutsNoneOfItsTextIntoTheException()
	{
		// Arrange
		using StubRestServer server = new(static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new UncooperativeContent(new InvalidDataException(AUTHORIZATION)) });
		using InventoryRestReader reader = new(Options(), server);

		// Act
		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		Assert.DoesNotContain(TOKEN, failure.ToString(), StringComparison.Ordinal);
	}

	// Every way to fail whose text could carry the token, the address, the path or what the server sent.
	[Theory]
	[InlineData("connection")]
	[InlineData("refused")]
	[InlineData("server error")]
	[InlineData("not a page")]
	[InlineData("broken body")]
	[InlineData("bad next")]
	public async Task ReadAllAsync_ThatFails_PutsNothingOfTheRequestOrTheAnswerIntoTheException(string failure)
	{
		// Arrange
		const string SENT = "zq9-Body";
		using StubRestServer server = new(_ => failure switch
		{
			"connection" => throw new HttpRequestException("Cannot reach " + FIRST + " with " + AUTHORIZATION, new IOException(TOKEN)),
			"refused" => StubRestServer.Json(SENT + TOKEN, HttpStatusCode.Forbidden),
			"server error" => new HttpResponseMessage(HttpStatusCode.InternalServerError) { ReasonPhrase = SENT, Content = new StringContent(SENT + TOKEN) },
			"not a page" => StubRestServer.Json("{\"" + SENT + "\":\"" + TOKEN + "\"}"),
			"broken body" => StubRestServer.Json("{\"results\":[" + SENT + TOKEN),
			_ => StubRestServer.Json("{\"next\":{\"" + SENT + "\":\"" + TOKEN + "\"},\"results\":[{\"id\":1}]}"),
		});
		using InventoryRestReader reader = new(Options(), server);

		// Act
		Exception exception = await Assert.ThrowsAnyAsync<Exception>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		Assert.IsNotType<NotImplementedException>(exception);
		string text = exception.ToString();
		foreach (string value in (string[])[TOKEN, SENT, "inventory.example", "api/things", "limit=2"])
		{
			Assert.DoesNotContain(value, text, StringComparison.OrdinalIgnoreCase);
		}
	}

	// A line break in a token, for example from a file that was read whole, must neither add a header nor be quoted back.
	[Theory]
	[InlineData(AUTHORIZATION + "\r\nX-Added: 1")]
	[InlineData(AUTHORIZATION + "\nX-Added: 1")]
	public async Task ReadAllAsync_OfACredentialWithALineBreak_SendsNothing(string authorization)
	{
		// Arrange
		InventoryRestOptions options = Options();
		options.AuthorizationProvider = _ => ValueTask.FromResult(authorization);
		using StubRestServer server = new(static _ => StubRestServer.Page("{\"id\":1}"));
		using InventoryRestReader reader = new(options, server);

		// Act
		Exception exception = await Assert.ThrowsAnyAsync<Exception>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));

		// Assert
		Assert.IsNotType<NotImplementedException>(exception);
		Assert.Empty(server.Requests);
		Assert.DoesNotContain(TOKEN, exception.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void CreateHandler_ForTheConnectionsOfTheReader_DoesNotFollowRedirectsAndRenewsConnections()
	{
		// Act: the handler is only looked at, so no connection is made.
		using SocketsHttpHandler handler = InventoryRestReader.CreateHandler();

		// Assert
		Assert.False(handler.AllowAutoRedirect);
		Assert.False(handler.UseCookies);
		Assert.NotEqual(Timeout.InfiniteTimeSpan, handler.PooledConnectionLifetime);
	}
}
