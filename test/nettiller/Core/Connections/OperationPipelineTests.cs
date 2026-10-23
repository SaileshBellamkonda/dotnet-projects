// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="OperationPipeline"/>: the order of the filters, what a filter may do with the continuation, and that state and exceptions pass through.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OperationPipelineTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceOperationContext Context() => new(DeviceOperationKind.SendCommand, "h", 22, "linux", "h:22");

	private sealed class RecordingFilter(string name, List<string> log) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			log.Add(name + ":before");
			try
			{
				return await continuation(cancellationToken);
			}
			finally
			{
				log.Add(name + ":after");
			}
		}
	}

	private sealed class DelegateFilter(Func<DeviceOperationContext, Func<CancellationToken, ValueTask<object?>>, CancellationToken, ValueTask<object?>> body) : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			object? result = await body(context, async token => await continuation(token), cancellationToken);
			return (T)result!;
		}
	}

	/// <summary>
	/// Verifies that the first filter is the outermost: filters run in the order given on the way in and in the reverse order on the way out, around the operation.
	/// </summary>
	[Fact]
	public async Task RunAsync_RunsTheFirstFilterOutermost()
	{
		// Arrange
		List<string> log = [];
		OperationPipeline pipeline = new([new RecordingFilter("a", log), new RecordingFilter("b", log), new RecordingFilter("c", log)]);

		// Act
		int result = await pipeline.RunAsync<int>(Context(), _ =>
		{
			log.Add("operation");
			return ValueTask.FromResult(42);
		}, Ct);

		// Assert
		Assert.Equal(42, result);
		Assert.Equal(["a:before", "b:before", "c:before", "operation", "c:after", "b:after", "a:after"], log);
	}

	/// <summary>
	/// Verifies that a pipeline without filters just runs the operation, and reports how many filters it has.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithoutFilters_RunsTheOperation()
	{
		// Arrange
		OperationPipeline pipeline = new([]);

		// Act
		string result = await pipeline.RunAsync(Context(), _ => ValueTask.FromResult("done"), Ct);

		// Assert
		Assert.Equal("done", result);
		Assert.Equal(0, pipeline.Count);
	}

	/// <summary>
	/// Verifies that the pipeline counts its filters.
	/// </summary>
	[Fact]
	public void Count_IsTheNumberOfFilters()
	{
		// Act
		OperationPipeline pipeline = new([new RecordingFilter("a", []), new RecordingFilter("b", [])]);

		// Assert
		Assert.Equal(2, pipeline.Count);
	}

	/// <summary>
	/// Verifies that every filter and the operation receive the same context and the cancellation token of the call.
	/// </summary>
	[Fact]
	public async Task RunAsync_HandsTheSameContextAndTokenToEveryone()
	{
		// Arrange
		DeviceOperationContext context = Context();
		List<DeviceOperationContext> seen = [];
		List<CancellationToken> tokens = [];
		using CancellationTokenSource source = new();
		DelegateFilter first = new(async (ctx, next, token) =>
		{
			seen.Add(ctx);
			tokens.Add(token);
			return await next(token);
		});
		DelegateFilter second = new(async (ctx, next, token) =>
		{
			seen.Add(ctx);
			tokens.Add(token);
			return await next(token);
		});
		OperationPipeline pipeline = new([first, second]);

		// Act
		_ = await pipeline.RunAsync<object?>(context, token =>
		{
			tokens.Add(token);
			return ValueTask.FromResult<object?>(null);
		}, source.Token);

		// Assert
		Assert.All(seen, item => Assert.Same(context, item));
		Assert.All(tokens, token => Assert.Equal(source.Token, token));
		Assert.Equal(3, tokens.Count);
	}

	/// <summary>
	/// Verifies that state a filter keeps in the bag reaches the filters inside it.
	/// </summary>
	[Fact]
	public async Task RunAsync_LetsAFilterPassStateInwardThroughTheBag()
	{
		// Arrange
		DelegateFilter outer = new(async (ctx, next, token) =>
		{
			ctx.Items["ticket"] = "T-1";
			return await next(token);
		});
		object? seen = null;
		DelegateFilter inner = new(async (ctx, next, token) =>
		{
			seen = ctx.Items["ticket"];
			return await next(token);
		});
		OperationPipeline pipeline = new([outer, inner]);

		// Act
		_ = await pipeline.RunAsync<object?>(Context(), _ => ValueTask.FromResult<object?>(null), Ct);

		// Assert
		Assert.Equal("T-1", seen);
	}

	/// <summary>
	/// Verifies that a filter that refuses by throwing stops everything after it, and the filters around it see the exception.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAFilterThrows_SkipsTheRestAndTheOuterFiltersSeeTheFailure()
	{
		// Arrange
		List<string> log = [];
		DelegateFilter refusing = new((_, _, _) => throw new DeviceUnsupportedException("refused by policy"));
		OperationPipeline pipeline = new([new RecordingFilter("outer", log), refusing, new RecordingFilter("inner", log)]);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await pipeline.RunAsync<int>(Context(), _ =>
		{
			log.Add("operation");
			return ValueTask.FromResult(1);
		}, Ct));

		// Assert
		Assert.Equal("refused by policy", failure.Message);
		Assert.Equal(["outer:before", "outer:after"], log);
	}

	/// <summary>
	/// Verifies that a filter may answer without calling the continuation, and then the operation never runs.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAFilterAnswersItself_NeverRunsTheOperation()
	{
		// Arrange
		bool ran = false;
		DelegateFilter cached = new((_, _, _) => ValueTask.FromResult<object?>("cached"));
		OperationPipeline pipeline = new([cached]);

		// Act
		string result = await pipeline.RunAsync(Context(), _ =>
		{
			ran = true;
			return ValueTask.FromResult("live");
		}, Ct);

		// Assert
		Assert.Equal("cached", result);
		Assert.False(ran);
	}

	/// <summary>
	/// Verifies that a filter may call the continuation twice (a retry) and that each call runs the operation and the filters inside it again.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenAFilterRetries_RunsEverythingInsideItAgain()
	{
		// Arrange
		List<string> log = [];
		int attempts = 0;
		DelegateFilter retrying = new(async (_, next, token) =>
		{
			try
			{
				return await next(token);
			}
			catch (DeviceBusyException)
			{
				log.Add("retry");
				return await next(token);
			}
		});
		OperationPipeline pipeline = new([retrying, new RecordingFilter("inner", log)]);

		// Act
		int result = await pipeline.RunAsync(Context(), _ =>
		{
			attempts++;
			return attempts == 1 ? throw new DeviceBusyException("busy") : ValueTask.FromResult(attempts);
		}, Ct);

		// Assert
		Assert.Equal(2, result);
		Assert.Equal(["inner:before", "inner:after", "retry", "inner:before", "inner:after"], log);
	}

	/// <summary>
	/// Verifies that an exception of the operation reaches the caller unchanged, through every filter.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheOperationThrows_TheCallerGetsTheSameException()
	{
		// Arrange
		InvalidOperationException expected = new("the operation failed");
		OperationPipeline pipeline = new([new RecordingFilter("a", []), new RecordingFilter("b", [])]);

		// Act
		InvalidOperationException actual = await Assert.ThrowsAsync<InvalidOperationException>(async () => await pipeline.RunAsync<int>(Context(), _ => throw expected, Ct));

		// Assert
		Assert.Same(expected, actual);
	}

	/// <summary>
	/// Verifies the argument checks of the pipeline.
	/// </summary>
	[Fact]
	public async Task Constructor_AndRunAsync_RefuseNulls()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => new OperationPipeline(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => new OperationPipeline([null!]));
		OperationPipeline pipeline = new([]);
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await pipeline.RunAsync<int>(null!, static _ => ValueTask.FromResult(1), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await pipeline.RunAsync<int>(Context(), null!, Ct));
	}
}
