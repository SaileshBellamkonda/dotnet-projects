// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>How a <see cref="ControlledCloseTransport"/> behaves when it is closed.</summary>
internal enum CloseBehavior
{
	/// <summary>The close completes at once.</summary>
	Complete,

	/// <summary>The close never completes until the test completes or faults it (a library whose stream and channel disposal wait for each other).</summary>
	Hang,

	/// <summary>The close throws at once.</summary>
	Throw,
}

/// <summary>
/// A transport that delegates to a <see cref="ScriptedDeviceTransport"/> but whose <see cref="DisposeAsync"/> a test controls:
/// it can complete, throw, or hang until the test releases it, the way a close that is blocked inside the wire library does.
/// </summary>
/// <remarks>
/// <see cref="Abort"/> counts the calls and, like a real transport, closes the channel of the scripted device (so <see cref="IsAlive"/> is <see langword="false"/> afterwards); a test can make it throw
/// to prove that the session contains a transport that breaks the contract.
/// </remarks>
internal sealed class ControlledCloseTransport(ScriptedDeviceTransport inner, CloseBehavior behavior) : IDeviceTransport, IAbortableTransport
{
	private readonly TaskCompletionSource _close = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource _closeStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _disposeCalls;

	private int _abortCalls;

	/// <summary>Gets a task that completes when <see cref="DisposeAsync"/> was first called.</summary>
	public Task CloseStarted => _closeStarted.Task;

	/// <summary>Gets how many times <see cref="DisposeAsync"/> was called.</summary>
	public int DisposeCalls => Volatile.Read(ref _disposeCalls);

	/// <summary>Gets how many times <see cref="Abort"/> was called (the session does so at most once, when it gives up on something).</summary>
	public int AbortCalls => Volatile.Read(ref _abortCalls);

	/// <summary>Gets or sets whether <see cref="Abort"/> throws, to prove the session contains a failing abort.</summary>
	public bool AbortThrows { get; set; }

	/// <summary>Gets the scripted device behind this transport.</summary>
	public ScriptedDeviceTransport Inner => inner;

	/// <inheritdoc/>
	public bool IsAlive => inner.IsAlive;

	/// <inheritdoc/>
	public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => inner.WriteAsync(data, cancellationToken);

	/// <inheritdoc/>
	public string ReadAvailable() => inner.ReadAvailable();

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => inner.WaitForDataAsync(timeout, cancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		_ = Interlocked.Increment(ref _disposeCalls);
		_ = _closeStarted.TrySetResult();
		await inner.DisposeAsync().ConfigureAwait(false);

		switch (behavior)
		{
			case CloseBehavior.Throw:
				throw new InvalidOperationException("The transport close failed.");
			case CloseBehavior.Hang:
				await _close.Task.ConfigureAwait(false);
				break;
			default:
				break;
		}
	}

	/// <inheritdoc/>
	public void Abort()
	{
		_ = Interlocked.Increment(ref _abortCalls);
		if (AbortThrows)
		{
			throw new InvalidOperationException("The abort failed.");
		}

		inner.Close();
	}

	/// <summary>Lets a hanging close finish normally.</summary>
	public void CompleteClose() => _close.TrySetResult();

	/// <summary>Makes a hanging close fail, as an abandoned close can when it finally unwinds.</summary>
	/// <param name="exception">The failure.</param>
	public void FailClose(Exception exception) => _close.TrySetException(exception);
}

/// <summary>
/// A session factory over scripted Linux devices whose transports are <see cref="ControlledCloseTransport"/> instances; the behavior of
/// the close is chosen per connection.
/// </summary>
internal sealed class ControlledCloseSessionFactory(ManualTimeProvider time, Func<int, CloseBehavior> behaviorOf) : IDeviceSessionFactory
{
	private readonly List<ControlledCloseTransport> _transports = [];

	private readonly Lock _sync = new();

	/// <summary>Gets the transports created so far, in connection order.</summary>
	public IReadOnlyList<ControlledCloseTransport> Transports
	{
		get
		{
			lock (_sync)
			{
				return [.. _transports];
			}
		}
	}

	/// <summary>Gets or sets a hook that customizes every new Linux device before its transport is attached.</summary>
	public Action<LinuxShellScript>? ConfigureLinux { get; set; }

	/// <inheritdoc/>
	public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);

		LinuxShellScript script = new();
		ConfigureLinux?.Invoke(script);
		ControlledCloseTransport transport;
		lock (_sync)
		{
			transport = new ControlledCloseTransport(script.Attach(time), behaviorOf(_transports.Count));
			_transports.Add(transport);
		}

		return await DeviceSession.CreateAsync(transport, options, cancellationToken).ConfigureAwait(false);
	}
}
