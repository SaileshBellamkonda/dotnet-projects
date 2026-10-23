// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="ActorScope"/>, the ambient scope that names the actor of the calls made inside it: nesting, restoration, and the rules of the execution context (the scope flows into what is awaited and started, and a value set
/// in a callee that has returned is not seen by the caller).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ActorScopeTests
{
	private static OperationActor Alice { get; } = new("alice");

	private static OperationActor Bob { get; } = new("bob");

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that no actor is ambient when no scope is active.
	/// </summary>
	[Fact]
	public void Current_WithoutAScope_IsNull()
	{
		// Assert
		Assert.Null(ActorScope.Current);
	}

	/// <summary>
	/// Verifies that the actor is ambient inside the scope and not after it.
	/// </summary>
	[Fact]
	public void Begin_MakesTheActorCurrentUntilTheScopeIsDisposed()
	{
		// Act
		IDisposable scope = ActorScope.Begin(Alice);
		OperationActor? inside = ActorScope.Current;
		scope.Dispose();

		// Assert
		Assert.Same(Alice, inside);
		Assert.Null(ActorScope.Current);
	}

	/// <summary>
	/// Verifies that scopes nest: the innermost actor is current, and disposing it makes the outer one current again.
	/// </summary>
	[Fact]
	public void Begin_Nested_RestoresTheOuterActor()
	{
		// Act
		using IDisposable outer = ActorScope.Begin(Alice);
		OperationActor? beforeInner = ActorScope.Current;
		OperationActor? insideInner;
		using (ActorScope.Begin(Bob))
		{
			insideInner = ActorScope.Current;
		}

		OperationActor? afterInner = ActorScope.Current;

		// Assert
		Assert.Same(Alice, beforeInner);
		Assert.Same(Bob, insideInner);
		Assert.Same(Alice, afterInner);
	}

	/// <summary>
	/// Verifies that disposing a scope twice changes nothing the second time, so a late second disposal cannot undo the scope that has taken its place.
	/// </summary>
	[Fact]
	public void Dispose_Twice_ChangesNothingTheSecondTime()
	{
		// Arrange
		using IDisposable outer = ActorScope.Begin(Alice);
		IDisposable inner = ActorScope.Begin(Bob);
		inner.Dispose();
		using IDisposable replacement = ActorScope.Begin(new OperationActor("carol"));

		// Act
		inner.Dispose();

		// Assert
		Assert.Equal("carol", ActorScope.Current?.Id);
	}

	/// <summary>
	/// Verifies that work which was started inside a scope keeps the chain of scopes it started with: when it begins and ends a scope of its own after the scope it started in has ended elsewhere, the actor it started with is
	/// current again, because ending a scope affects only the flow that ends it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task StartedWork_BeginningItsOwnScope_ReturnsToTheActorItStartedWith_AfterTheOuterScopeEnded()
	{
		// Arrange
		TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<string?[]> started;
		using (ActorScope.Begin(Alice))
		{
			started = Task.Run(async () =>
			{
				await released.Task.ConfigureAwait(false);
				string? before = ActorScope.Current?.Id;
				string? inside;
				using (ActorScope.Begin(Bob))
				{
					inside = ActorScope.Current?.Id;
				}

				string?[] result = [before, inside, ActorScope.Current?.Id];
				return result;
			}, Ct);
		}

		// Act
		released.SetResult();
		string?[] seen = await started;

		// Assert
		Assert.Equal(["alice", "bob", "alice"], seen);
		Assert.Null(ActorScope.Current);
	}

	/// <summary>
	/// Verifies that disposing an outer scope while an inner one is still open changes nothing for the code in the inner scope, and that once the inner one ends the ambient actor is none: the outer scope has already ended and
	/// must not come back.
	/// </summary>
	[Fact]
	public void Dispose_OuterScopeFirst_NeverBringsBackTheActorOfAnEndedScope()
	{
		// Arrange
		IDisposable outer = ActorScope.Begin(Alice);
		IDisposable inner = ActorScope.Begin(Bob);

		// Act
		outer.Dispose();
		OperationActor? whileInnerIsOpen = ActorScope.Current;
		inner.Dispose();

		// Assert
		Assert.Same(Bob, whileInnerIsOpen);
		Assert.Null(ActorScope.Current);
	}

	/// <summary>
	/// Verifies that ending a scope in a flow whose chain never held it changes nothing: a scope begun inside a task that has returned is not part of the chain of the caller, and ending it there must leave the ambient actor of the caller alone.
	/// </summary>
	[Fact]
	public async Task Dispose_InAFlowThatNeverHeldTheScope_LeavesTheAmbientActorAlone()
	{
		// Arrange
		using IDisposable outer = ActorScope.Begin(Alice);
		IDisposable? inner = null;
		await Task.Run(() => inner = ActorScope.Begin(Bob), Ct);

		// Act
		inner!.Dispose();

		// Assert
		Assert.Same(Alice, ActorScope.Current);
	}

	/// <summary>
	/// Verifies that disposing a middle scope out of order leaves the innermost one current, and that when the innermost one ends the actor of the nearest scope that is still open is current again, skipping the ended one.
	/// </summary>
	[Fact]
	public void Dispose_MiddleScopeFirst_RestoresTheNearestScopeThatIsStillOpen()
	{
		// Arrange
		using IDisposable outer = ActorScope.Begin(Alice);
		IDisposable middle = ActorScope.Begin(Bob);
		IDisposable innermost = ActorScope.Begin(new OperationActor("carol"));

		// Act
		middle.Dispose();
		string? afterMiddle = ActorScope.Current?.Id;
		innermost.Dispose();

		// Assert
		Assert.Equal("carol", afterMiddle);
		Assert.Same(Alice, ActorScope.Current);
	}

	/// <summary>
	/// Verifies that the scope ends when the code inside it throws, so the actor of a failed block is not left ambient for the code that handles the failure.
	/// </summary>
	[Fact]
	public void Begin_WhenTheCodeInsideThrows_EndsTheScope()
	{
		// Arrange
		OperationActor? insideTheBlock = null;

		void Block()
		{
			using (ActorScope.Begin(Alice))
			{
				insideTheBlock = ActorScope.Current;
				throw new InvalidOperationException("the block failed");
			}
		}

		// Act
		_ = Assert.Throws<InvalidOperationException>(Block);

		// Assert
		Assert.Same(Alice, insideTheBlock);
		Assert.Null(ActorScope.Current);
	}

	/// <summary>
	/// Verifies that the scope ends when the awaited code inside it is cancelled. The ambient actor is read inside the asynchronous block, after the scope was left, because a value set in an asynchronous
	/// method is never seen by its caller whether or not the scope was disposed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Begin_WhenTheCodeInsideIsCancelled_EndsTheScope()
	{
		// Arrange
		using CancellationTokenSource source = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		await source.CancelAsync();
		OperationActor? insideTheBlock = null;
		OperationActor? afterTheBlock = Alice;

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
		{
			try
			{
				using (ActorScope.Begin(Alice))
				{
					insideTheBlock = ActorScope.Current;
					await Task.Delay(TimeSpan.FromMinutes(1), source.Token);
				}
			}
			finally
			{
				afterTheBlock = ActorScope.Current;
			}
		});

		// Assert
		Assert.Same(Alice, insideTheBlock);
		Assert.Null(afterTheBlock);
	}

	/// <summary>
	/// Verifies that a missing actor is refused.
	/// </summary>
	[Fact]
	public void Begin_WithANullActor_Throws()
	{
		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => ActorScope.Begin(null!));
	}

	/// <summary>
	/// Verifies that the scope flows into the code that is awaited inside it, across a real suspension, and is gone after it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Scope_FlowsIntoAwaitedCode_AndEndsWithTheUsing()
	{
		// Arrange
		static async Task<OperationActor?> ReadAfterYieldAsync()
		{
			await Task.Yield();
			await Task.Delay(1, Ct).ConfigureAwait(false);
			return ActorScope.Current;
		}

		OperationActor? seen;
		using (ActorScope.Begin(Alice))
		{
			// Act
			seen = await ReadAfterYieldAsync();
		}

		// Assert
		Assert.Same(Alice, seen);
		Assert.Null(ActorScope.Current);
	}

	/// <summary>
	/// Verifies that concurrent flows keep their own actor: two flows that begin different scopes and interleave never see each other's actor.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Scope_InConcurrentFlows_KeepsEachFlowsOwnActor()
	{
		// Arrange
		static async Task<string?[]> RunAsync(OperationActor actor, Task gate)
		{
			using (ActorScope.Begin(actor))
			{
				string? first = ActorScope.Current?.Id;
				await gate.ConfigureAwait(false);
				await Task.Yield();
				return [first, ActorScope.Current?.Id];
			}
		}

		TaskCompletionSource open = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Task<string?[]> forAlice = RunAsync(Alice, open.Task);
		Task<string?[]> forBob = RunAsync(Bob, open.Task);
		open.SetResult();
		string?[][] results = await Task.WhenAll(forAlice, forBob);

		// Assert
		Assert.Equal(["alice", "alice"], results[0]);
		Assert.Equal(["bob", "bob"], results[1]);
		Assert.Null(ActorScope.Current);
	}

	/// <summary>
	/// Verifies the documented limit of an ambient value: a scope that an asynchronous callee began is not seen by the caller once the callee has returned.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Begin_InAnAsyncCallee_IsNotSeenByTheCaller()
	{
		// Arrange
		List<IDisposable> scopes = [];
		static async Task BeginInCalleeAsync(List<IDisposable> scopes)
		{
			scopes.Add(ActorScope.Begin(Alice));
			await Task.Yield();
		}

		// Act
		await BeginInCalleeAsync(scopes);
		OperationActor? seenByTheCaller = ActorScope.Current;
		foreach (IDisposable scope in scopes)
		{
			scope.Dispose();
		}

		// Assert
		Assert.Null(seenByTheCaller);
	}

	/// <summary>
	/// Verifies that work which is started inside a scope and is still running when the scope ends keeps the actor it started with.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task StartedWork_KeepsTheActorItStartedWith_AfterTheScopeEnded()
	{
		// Arrange
		TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<string?> started;
		using (ActorScope.Begin(Alice))
		{
			started = Task.Run(async () =>
			{
				await released.Task.ConfigureAwait(false);
				return ActorScope.Current?.Id;
			}, Ct);
		}

		// Act
		released.SetResult();
		string? seen = await started;

		// Assert
		Assert.Equal("alice", seen);
		Assert.Null(ActorScope.Current);
	}
}
