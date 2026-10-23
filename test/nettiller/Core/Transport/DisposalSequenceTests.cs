// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DisposalSequence"/>: every resource is disposed by exactly one party, the worker walking the sequence or the force close that
/// runs after the worker blocked.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The resources are handed to the sequence under test, which disposes them; that is what the tests assert.")]
public sealed class DisposalSequenceTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static BoundedCloser NewCloser() => new(TimeSpan.FromSeconds(10), new ManualTimeProvider(), logger: null, "sw01", 22, "cisco_ios");

	private static int Count(List<string> order)
	{
		lock (order)
		{
			return order.Count;
		}
	}

	private static void WaitUntil(Func<bool> condition) =>
		Assert.True(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(30)), "The condition was not reached.");

	#region DisposeInOrder

	/// <summary>
	/// Verifies that the resources are disposed in order, that a <see langword="null"/> entry is skipped, that a failing resource does not stop the
	/// ones after it, and that a second walk disposes nothing again.
	/// </summary>
	[Fact]
	public void DisposeInOrder_DisposesEachResourceOnceInOrderDespiteFailures()
	{
		// Arrange
		List<string> order = [];
		DisposalSequence sequence = new([new Recording("a", order), null, new Recording("b", order, throws: true), new Recording("c", order)]);

		// Act
		sequence.DisposeInOrder();
		sequence.DisposeInOrder();

		// Assert
		Assert.Equal(["a", "b", "c"], order);
	}

	#endregion

	#region ForceCloseRemaining

	/// <summary>
	/// Verifies that the force close disposes every unclaimed resource, each on its own task, and that a later walk of the sequence disposes nothing
	/// a second time.
	/// </summary>
	[Fact]
	public void ForceCloseRemaining_DisposesEveryUnclaimedResourceOnceAndTheWalkSkipsThem()
	{
		// Arrange
		List<string> order = [];
		BoundedCloser closer = NewCloser();
		DisposalSequence sequence = new([new Recording("a", order), null, new Recording("b", order), new Recording("c", order)]);

		// Act
		int started = sequence.ForceCloseRemaining(closer);
		WaitUntil(() => Count(order) == 3);
		sequence.DisposeInOrder();

		// Assert
		Assert.Equal(3, started);
		Assert.Equal(["a", "b", "c"], order.Order(StringComparer.Ordinal));
		Assert.Equal(3, order.Count);
	}

	/// <summary>
	/// Verifies the situation it exists for: the worker blocks in the middle of the sequence, and the force close disposes the resources after the blocked
	/// one (from other threads, while it is still blocked) but leaves the blocked resource alone; when the worker finally returns it does not dispose them again.
	/// </summary>
	[Fact]
	public async Task ForceCloseRemaining_WhileTheWorkerIsBlocked_DisposesTheRestButNotTheBlockedResource()
	{
		// Arrange
		using ManualResetEventSlim started = new();
		using ManualResetEventSlim release = new();
		List<string> order = [];
		BoundedCloser closer = NewCloser();
		DisposalSequence sequence = new([new Recording("stream", order), new Blocking(started, release, "client", order), new Recording("bastion", order), new Recording("forward", order)]);
		Task worker = Task.Run(sequence.DisposeInOrder, Ct);
		Assert.True(started.Wait(TimeSpan.FromSeconds(30), Ct));

		// Act
		int forced = sequence.ForceCloseRemaining(closer);
		WaitUntil(() => Count(order) == 3);
		string[] whileBlocked = [.. order];
		release.Set();
		await worker.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal(2, forced);
		Assert.Equal(["bastion", "forward", "stream"], whileBlocked.Order(StringComparer.Ordinal));
		Assert.Equal(["bastion", "client", "forward", "stream"], order.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies argument validation.
	/// </summary>
	[Fact]
	public void Constructor_AndForceCloseRemaining_WithNull_Throw()
	{
		// Arrange, Act & Assert
		Assert.Throws<ArgumentNullException>(() => new DisposalSequence(null!));
		Assert.Throws<ArgumentNullException>(() => new DisposalSequence([]).ForceCloseRemaining(null!));
	}

	#endregion

	private sealed class Recording(string name, List<string> order, bool throws = false) : IDisposable
	{
		public void Dispose()
		{
			lock (order)
			{
				order.Add(name);
			}

			if (throws)
			{
				throw new InvalidOperationException("dispose failed");
			}
		}
	}

	private sealed class Blocking(ManualResetEventSlim started, ManualResetEventSlim release, string name, List<string> order) : IDisposable
	{
		public void Dispose()
		{
			started.Set();
			release.Wait();
			lock (order)
			{
				order.Add(name);
			}
		}
	}
}
