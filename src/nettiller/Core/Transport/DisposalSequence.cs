// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// An ordered set of resources that is disposed one by one on a worker thread, where each resource is disposed by exactly one party:
/// the worker walking the sequence, or <see cref="ForceCloseRemaining"/> after the worker blocked.
/// </summary>
/// <remarks>
/// <para>
/// A library's close can block forever (a lock inversion between closing the shell stream and the channel the server closes at
/// the same moment). The worker then never reaches the resources after the blocked one: the client, the forwarded port, and the jump
/// host client, whose connections would stay open and keep the device's VTY line. A blocked close does not stop the socket from being torn
/// down from another thread (a client disposed from a third thread closes the TCP
/// connection even though the call itself never returns), so <see cref="ForceCloseRemaining"/> disposes every resource the worker has not
/// claimed yet, each on its own thread-pool task so that one more blocked disposal cannot hold back the others.
/// </para>
/// <para>
/// Claiming is atomic: a resource is disposed once, whichever party claims it first. The resource the worker is blocked on is already
/// claimed and is left alone (it is the leaked part). Nothing here throws once the sequence exists.
/// </para>
/// <para>
/// A transport builds one sequence per connection from the resources it owns (in the order they must be released), runs <see cref="DisposeInOrder"/> through
/// <see cref="BoundedCloser.RunAsync(Action)"/> and, when that wait is abandoned, calls <see cref="ForceCloseRemaining"/> with the same closer. The SSH package and a transport written
/// by a third party use the type through the same public members. The sequence takes over the disposal of the resources it holds but is not disposable itself; both methods are safe to call
/// from any thread and more than once.
/// </para>
/// </remarks>
public sealed class DisposalSequence
{
	private readonly IDisposable?[] _resources;

	private readonly int[] _claimed;

	/// <summary>Initializes a new instance of the <see cref="DisposalSequence"/> class.</summary>
	/// <param name="resources">The resources in disposal order; <see langword="null"/> entries are skipped. The sequence copies the list: later changes to the source are not seen.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="resources"/> is <see langword="null"/>.</exception>
	public DisposalSequence(IEnumerable<IDisposable?> resources)
	{
		ArgumentNullException.ThrowIfNull(resources);

		_resources = [.. resources];
		_claimed = new int[_resources.Length];
	}

	/// <summary>Disposes the resources in order, skipping the ones that were already claimed; a resource that throws does not stop the ones after it.</summary>
	/// <remarks>Blocks the calling thread for as long as a disposal blocks, so run it through <see cref="BoundedCloser.RunAsync(Action)"/> and not on a thread that must stay free. It never throws.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Disposal must never throw: every resource is released even when an earlier one fails, and the failures carry no information the caller can act on.")]
	public void DisposeInOrder()
	{
		for (int index = 0; index < _resources.Length; index++)
		{
			if (!TryClaim(index))
			{
				continue;
			}

			try
			{
				_resources[index]?.Dispose();
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}
	}

	/// <summary>Disposes every resource that nobody claimed yet, each on its own detached thread-pool task, without waiting.</summary>
	/// <param name="closer">Starts the detached tasks and swallows their failures.</param>
	/// <returns>The number of resources handed to a detached disposal.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="closer"/> is <see langword="null"/>.</exception>
	/// <remarks>Returns at once. A resource whose disposal is already running on the worker, or has finished, is not disposed again.</remarks>
	public int ForceCloseRemaining(BoundedCloser closer)
	{
		ArgumentNullException.ThrowIfNull(closer);

		int started = 0;
		for (int index = 0; index < _resources.Length; index++)
		{
			if (!TryClaim(index))
			{
				continue;
			}

			IDisposable? resource = _resources[index];
			closer.RunDetached(() => resource?.Dispose());
			started++;
		}

		return started;
	}

	private bool TryClaim(int index) =>
		_resources[index] is not null && Interlocked.Exchange(ref _claimed[index], 1) == 0;
}
