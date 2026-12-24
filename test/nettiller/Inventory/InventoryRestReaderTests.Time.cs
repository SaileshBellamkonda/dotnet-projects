// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

// Retries, time limits and cancellation, all on a manual clock. A reader that waited on the system clock would not finish while only this clock moves.
public sealed partial class InventoryRestReaderTests
{
	// Moves the clock in small steps until the read ends. The short pause lets what a timer released run before the next step.
	private static async Task<IReadOnlyList<JsonElement>> OnClockAsync(ManualTimeProvider clock, Task<IReadOnlyList<JsonElement>> read)
	{
		for (int step = 0; step < 2000 && !read.IsCompleted; step++)
		{
			clock.Advance(TimeSpan.FromMilliseconds(500));
			_ = await Task.WhenAny(read, Task.Delay(TimeSpan.FromMilliseconds(5), Ct));
		}

		Assert.True(read.IsCompleted, "The read did not end while the clock moved: does it wait on the clock it was given?");
		return await read;
	}

	private static HttpResponseMessage Unavailable(HttpStatusCode status, RetryConditionHeaderValue? retryAfter)
	{
		HttpResponseMessage response = StubRestServer.Json("{}", status);
		response.Headers.RetryAfter = retryAfter;
		return response;
	}

	private static async Task<TimeSpan> WaitBeforeTheSecondRequestAsync(ManualTimeProvider clock, HttpStatusCode status, RetryConditionHeaderValue? retryAfter)
	{
		using StubRestServer server = new(number => number == 0 ? Unavailable(status, retryAfter) : StubRestServer.Page("{\"id\":1}"), clock);
		using InventoryRestReader reader = new(Options(), server, clock);

		IReadOnlyList<JsonElement> items = await OnClockAsync(clock, reader.ReadAllAsync(PATH, FollowNext, Ct));

		Assert.Equal([1], Ids(items));
		Assert.Equal(2, server.Requests.Count);
		Assert.Equal(AUTHORIZATION, server.Requests[1].Authorization);
		return server.Requests[1].At - server.Requests[0].At;
	}

	[Theory]
	[InlineData(HttpStatusCode.TooManyRequests)]
	[InlineData(HttpStatusCode.BadGateway)]
	[InlineData(HttpStatusCode.ServiceUnavailable)]
	[InlineData(HttpStatusCode.GatewayTimeout)]
	public async Task ReadAllAsync_OfAServerThatAsksToWait_AsksAgainAfterThatTime(HttpStatusCode status)
	{
		// Act
		TimeSpan waited = await WaitBeforeTheSecondRequestAsync(new ManualTimeProvider(), status, new RetryConditionHeaderValue(TimeSpan.FromSeconds(7)));

		// Assert
		Assert.InRange(waited, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(20));
	}

	[Fact]
	public async Task ReadAllAsync_OfARetryAfterDate_WaitsUntilThen()
	{
		// Arrange
		ManualTimeProvider clock = new();

		// Act
		TimeSpan waited = await WaitBeforeTheSecondRequestAsync(clock, HttpStatusCode.ServiceUnavailable, new RetryConditionHeaderValue(clock.GetUtcNow() + TimeSpan.FromSeconds(10)));

		// Assert
		Assert.InRange(waited, TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(25));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReadAllAsync_OfARetryAfterOfADay_WaitsNoLongerThanTheLongestDelay(bool asDate)
	{
		// Arrange
		ManualTimeProvider clock = new();
		RetryConditionHeaderValue day = asDate ? new(clock.GetUtcNow() + TimeSpan.FromDays(1)) : new(TimeSpan.FromDays(1));

		// Act
		TimeSpan waited = await WaitBeforeTheSecondRequestAsync(clock, HttpStatusCode.TooManyRequests, day);

		// Assert
		Assert.InRange(waited, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1));
	}

	// Without a header, or with a date that has passed, the request is still sent again, within the longest delay.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReadAllAsync_WithoutAUsableRetryAfter_AsksAgain(bool passedDate)
	{
		// Arrange
		ManualTimeProvider clock = new();
		RetryConditionHeaderValue? header = passedDate ? new(clock.GetUtcNow() - TimeSpan.FromHours(1)) : null;

		// Act
		TimeSpan waited = await WaitBeforeTheSecondRequestAsync(clock, HttpStatusCode.ServiceUnavailable, header);

		// Assert
		Assert.InRange(waited, TimeSpan.Zero, TimeSpan.FromMinutes(1));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	public async Task ReadAllAsync_OfAServerThatStaysUnavailable_GivesUpAfterTheRetries(int retries)
	{
		// Arrange
		ManualTimeProvider clock = new();
		InventoryRestOptions options = Options();
		options.MaxRetries = retries;
		using StubRestServer server = new(static _ => Unavailable(HttpStatusCode.ServiceUnavailable, new RetryConditionHeaderValue(TimeSpan.FromSeconds(1))), clock);
		using InventoryRestReader reader = new(options, server, clock);

		// Act
		HttpRequestException failure = await Assert.ThrowsAsync<HttpRequestException>(() => OnClockAsync(clock, reader.ReadAllAsync(PATH, FollowNext, Ct)));

		// Assert
		Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
		Assert.Equal(retries + 1, server.Requests.Count);
	}

	[Fact]
	public async Task ReadAllAsync_WhoseRetriesPassTheListTimeout_EndsWithATimeout()
	{
		// Arrange
		ManualTimeProvider clock = new();
		InventoryRestOptions options = Options();
		options.MaxRetries = 100;
		options.ListTimeout = TimeSpan.FromMinutes(2);
		using StubRestServer server = new(static _ => Unavailable(HttpStatusCode.TooManyRequests, new RetryConditionHeaderValue(TimeSpan.FromSeconds(30))), clock);
		using InventoryRestReader reader = new(options, server, clock);

		// Act and Assert
		_ = await Assert.ThrowsAsync<TimeoutException>(() => OnClockAsync(clock, reader.ReadAllAsync(PATH, FollowNext, Ct)));
		Assert.InRange(server.Requests.Count, 2, 5);
	}

	// Every page arrives within the request timeout, and the listing as a whole takes too long.
	[Fact]
	public async Task ReadAllAsync_OfPagesThatTogetherPassTheListTimeout_EndsWithATimeout()
	{
		// Arrange
		ManualTimeProvider clock = new();
		InventoryRestOptions options = Options();
		options.RequestTimeout = TimeSpan.FromMinutes(10);
		using StubRestServer server = new(
			number =>
			{
				clock.Advance(TimeSpan.FromMinutes(2));
				return StubRestServer.Page("{\"id\":1}", number < 9 ? "https://inventory.example/api/things/?offset=1" : null);
			},
			clock);
		using InventoryRestReader reader = new(options, server, clock);

		// Act and Assert
		_ = await Assert.ThrowsAsync<TimeoutException>(() => reader.ReadAllAsync(PATH, FollowNext, Ct));
		Assert.InRange(server.Requests.Count, 1, 3);
	}

	[Fact]
	public async Task ReadAllAsync_OfARequestThatIsNotAnswered_EndsWithATimeout()
	{
		// Arrange
		ManualTimeProvider clock = new();
		using StubRestServer server = new(
			static async (_, cancellationToken) =>
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
				return StubRestServer.Page("{\"id\":1}");
			},
			clock);
		InventoryRestOptions options = Options();
		options.MaxRetries = 0;
		using InventoryRestReader reader = new(options, server, clock);

		// Act and Assert
		_ = await Assert.ThrowsAsync<TimeoutException>(() => OnClockAsync(clock, reader.ReadAllAsync(PATH, FollowNext, Ct)));
		Assert.InRange(clock.Elapsed, options.RequestTimeout, options.RequestTimeout + TimeSpan.FromSeconds(15));
	}

	[Fact]
	public async Task ReadAllAsync_OfABodyThatStalls_EndsWithATimeout()
	{
		// Arrange
		ManualTimeProvider clock = new();
		using MeteredContent content = new(Encoding.UTF8.GetBytes("{\"results\":["), stalls: true);
		using StubRestServer server = new(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = content }, clock);
		InventoryRestOptions options = Options();
		options.MaxRetries = 0;
		using InventoryRestReader reader = new(options, server, clock);

		// Act and Assert
		_ = await Assert.ThrowsAsync<TimeoutException>(() => OnClockAsync(clock, reader.ReadAllAsync(PATH, FollowNext, Ct)));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ReadAllAsync_ThatIsCancelledWhileItWaits_EndsWithACancellationAndSendsNothingMore(bool betweenRetries)
	{
		// Arrange
		ManualTimeProvider clock = new();
		using StubRestServer server = new(
			async (_, cancellationToken) =>
			{
				if (!betweenRetries)
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
				}

				return Unavailable(HttpStatusCode.ServiceUnavailable, new RetryConditionHeaderValue(TimeSpan.FromSeconds(20)));
			},
			clock);
		using InventoryRestReader reader = new(Options(), server, clock);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<IReadOnlyList<JsonElement>> read = reader.ReadAllAsync(PATH, FollowNext, cancel.Token);

		// Act
		await cancel.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(TimeSpan.FromSeconds(30), Ct));
		clock.Advance(TimeSpan.FromMinutes(1));
		_ = Assert.Single(server.Requests);
	}
}
