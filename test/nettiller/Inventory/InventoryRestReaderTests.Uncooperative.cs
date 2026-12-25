// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

// A handler, a stream or a credential provider of a host need not observe the token it is given. The time limits and the cancellation of the caller end the read all the same,
// so that one of them cannot hold a listing, and every caller that shares it, for good.
public sealed partial class InventoryRestReaderTests
{
	private static InventoryRestOptions WithoutRetries()
	{
		InventoryRestOptions options = Options();
		options.MaxRetries = 0;
		return options;
	}

	private static Task<T> Never<T>() => new TaskCompletionSource<T>().Task;

	[Theory]
	[InlineData("handler")]
	[InlineData("body")]
	[InlineData("provider")]
	public async Task ReadAllAsync_OfAPartThatIgnoresCancellation_EndsWithATimeout(string part)
	{
		// Arrange
		ManualTimeProvider clock = new();
		InventoryRestOptions options = WithoutRetries();
		if (part == "provider")
		{
			options.AuthorizationProvider = static _ => new ValueTask<string>(Never<string>());
		}

		using StubRestServer server = new(
			(_, _) => part == "handler"
				? Never<HttpResponseMessage>()
				: Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new UncooperativeContent() }),
			clock);
		using InventoryRestReader reader = new(options, server, clock);

		// Act and Assert
		_ = await Assert.ThrowsAsync<TimeoutException>(() => OnClockAsync(clock, reader.ReadAllAsync(PATH, FollowNext, Ct)));
	}

	[Theory]
	[InlineData("handler")]
	[InlineData("body")]
	[InlineData("provider")]
	public async Task ReadAllAsync_ThatIsCancelledOverAPartThatIgnoresCancellation_EndsWithACancellation(string part)
	{
		// Arrange
		InventoryRestOptions options = WithoutRetries();
		if (part == "provider")
		{
			options.AuthorizationProvider = static _ => new ValueTask<string>(Never<string>());
		}

		using StubRestServer server = new((_, _) => part == "handler"
			? Never<HttpResponseMessage>()
			: Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new UncooperativeContent() }));
		using InventoryRestReader reader = new(options, server);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<IReadOnlyList<JsonElement>> read = reader.ReadAllAsync(PATH, FollowNext, cancel.Token);

		// Act
		await cancel.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(TimeSpan.FromSeconds(30), Ct));
	}

	// An answer that arrives after its request was given up is released, or its connection would stay open.
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The reader releases the answer, which is what the test checks.")]
	public async Task ReadAllAsync_OfAnAnswerThatArrivesTooLate_ReleasesIt()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TaskCompletionSource<HttpResponseMessage> answer = new();
		using StubRestServer server = new((_, _) => answer.Task, clock);
		using InventoryRestReader reader = new(WithoutRetries(), server, clock);
		_ = await Assert.ThrowsAsync<TimeoutException>(() => OnClockAsync(clock, reader.ReadAllAsync(PATH, FollowNext, Ct)));
		UncooperativeContent content = new();

		// Act
		answer.SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });

		// Assert
		await content.Released.WaitAsync(TimeSpan.FromSeconds(30), Ct);
	}

	// A body whose stream never ends a read, or fails it with a given exception, whatever its token says.
	private sealed class UncooperativeContent(Exception? failure = null) : HttpContent
	{
		private readonly TaskCompletionSource _released = new();

		public Task Released => _released.Task;

		protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();

		protected override bool TryComputeLength(out long length)
		{
			length = 0;
			return false;
		}

		protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult<Stream>(new UncooperativeStream(failure));

		protected override void Dispose(bool disposing)
		{
			_ = _released.TrySetResult();
			base.Dispose(disposing);
		}
	}

	private sealed class UncooperativeStream(Exception? failure) : MemoryStream
	{
		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			new(failure is null ? Never<int>() : Task.FromException<int>(failure));
	}
}
