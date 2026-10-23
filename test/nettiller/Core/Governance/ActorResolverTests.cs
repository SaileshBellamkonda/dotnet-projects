// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="ActorResolver"/>, the rule that decides the actor of a call: the actor the target names, else the ambient scope, else the provider; and that a provider which throws refuses the call with fixed text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ActorResolverTests
{
	private static OperationActor Explicit { get; } = new("explicit");

	private static OperationActor Ambient { get; } = new("ambient");

	private static OperationActor FromProvider { get; } = new("provider");

	/// <summary>
	/// Verifies that the actor of the target wins over the ambient scope and the provider, and that neither of them is asked.
	/// </summary>
	[Fact]
	public void Resolve_WithAnExplicitActor_ReturnsItWithoutAskingTheProvider()
	{
		// Arrange
		CountingProvider provider = new(FromProvider);
		using IDisposable scope = ActorScope.Begin(Ambient);

		// Act
		OperationActor? actor = ActorResolver.Resolve(Explicit, provider);

		// Assert
		Assert.Same(Explicit, actor);
		Assert.Equal(0, provider.Calls);
	}

	/// <summary>
	/// Verifies that the ambient scope wins over the provider, and that the provider is not asked.
	/// </summary>
	[Fact]
	public void Resolve_WithAnAmbientScope_ReturnsItWithoutAskingTheProvider()
	{
		// Arrange
		CountingProvider provider = new(FromProvider);
		using IDisposable scope = ActorScope.Begin(Ambient);

		// Act
		OperationActor? actor = ActorResolver.Resolve(null, provider);

		// Assert
		Assert.Same(Ambient, actor);
		Assert.Equal(0, provider.Calls);
	}

	/// <summary>
	/// Verifies that the provider is asked once, and only when the target and the scope name nobody.
	/// </summary>
	[Fact]
	public void Resolve_WithNeitherTargetNorScope_AsksTheProviderOnce()
	{
		// Arrange
		CountingProvider provider = new(FromProvider);

		// Act
		OperationActor? actor = ActorResolver.Resolve(null, provider);

		// Assert
		Assert.Same(FromProvider, actor);
		Assert.Equal(1, provider.Calls);
	}

	/// <summary>
	/// Verifies that a provider that answers nothing means an anonymous caller, and that no provider at all does too.
	/// </summary>
	[Fact]
	public void Resolve_WithAProviderThatAnswersNullOrNoProvider_IsAnonymous()
	{
		// Act
		OperationActor? fromNullProvider = ActorResolver.Resolve(null, new CountingProvider(null));
		OperationActor? withoutProvider = ActorResolver.Resolve(null, null);

		// Assert
		Assert.Null(fromNullProvider);
		Assert.Null(withoutProvider);
	}

	/// <summary>
	/// Verifies that a provider that throws refuses the call with <see cref="DeviceUnsupportedException"/> and fixed text that holds the reason code, and that what the provider threw is neither in the message nor chained.
	/// </summary>
	[Fact]
	public void Resolve_WhenTheProviderThrows_RefusesWithTheFixedText()
	{
		// Arrange
		CountingProvider provider = new(null) { Throws = new InvalidOperationException("token alice-secret-4711 rejected") };

		// Act
		DeviceUnsupportedException refusal = Assert.Throws<DeviceUnsupportedException>(() => ActorResolver.Resolve(null, provider));

		// Assert
		Assert.Equal("The actor of the request could not be determined (reason code: actor.failed). Nothing was sent to the device.", refusal.Message);
		Assert.Null(refusal.InnerException);
		Assert.DoesNotContain("4711", refusal.ToString(), StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.Unsupported, DeviceExceptionSanitizer.Describe(refusal).FailureKind);
		Assert.True(ReasonCodes.IsValid(ActorResolver.FAILED_CODE));
	}

	/// <summary>
	/// Verifies that a fatal <see cref="OutOfMemoryException"/> from a provider is not taken for a failure of the provider: it is not caught.
	/// </summary>
	[Fact]
	[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "The test proves that the fatal exception is not caught.")]
	public void Resolve_WhenTheProviderRunsOutOfMemory_DoesNotCatchIt()
	{
		// Arrange
		CountingProvider provider = new(null) { Throws = new OutOfMemoryException() };

		// Act and Assert
		_ = Assert.Throws<OutOfMemoryException>(() => ActorResolver.Resolve(null, provider));
	}

	/// <summary>
	/// Verifies that a provider that would throw is not asked when the target or the scope already names the actor, so that its failure cannot refuse a call that has an actor.
	/// </summary>
	[Fact]
	public void Resolve_WithAnActorAlready_DoesNotReachAThrowingProvider()
	{
		// Arrange
		CountingProvider provider = new(null) { Throws = new InvalidOperationException("never asked") };

		// Act
		OperationActor? actor = ActorResolver.Resolve(Explicit, provider);

		// Assert
		Assert.Same(Explicit, actor);
		Assert.Equal(0, provider.Calls);
	}

	private sealed class CountingProvider(OperationActor? actor) : IActorProvider
	{
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public Exception? Throws { get; init; }

		public OperationActor? GetActor()
		{
			_ = Interlocked.Increment(ref _calls);
			return Throws is { } thrown ? throw thrown : actor;
		}
	}
}
