// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Gives a simulated Linux host the real text of <c>ip link show</c> for an interface, instead of text rendered by <see cref="PortStatusRenderer"/>: an interface state that is backed by a real
/// kernel implements it, and the Linux device of the PortDown matrix then answers its status command with what the kernel printed.
/// </summary>
internal interface IKernelLinkText
{
	/// <summary>Runs <c>ip link show</c> for an interface and returns what it printed.</summary>
	/// <param name="linuxName">The name of the interface, as typed to the host.</param>
	/// <returns>The lines of output (standard output and standard error); for an interface the kernel does not have, the error line of the command.</returns>
	IReadOnlyList<string> ShowLink(string linuxName);
}

/// <summary>
/// The interface state of a simulated device read from, and written to, the real kernel of a node of a containerlab lab, through <see cref="KernelExec"/> (<c>DeployedContainerLab.ExecAsync</c>
/// in production): the state behind the vendor CLI of the hybrid PortDown suite.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reads.</b> <see cref="Read"/> takes <c>ip -o link show</c> for every interface of the node in one command and keeps the parsed snapshot for a short lifetime (300 milliseconds by default): one
/// SSH session of the orchestration reads the status of the port a few times in quick succession, and an exec costs 0.15 to 0.2 seconds on a quiet box. The flags of the line are the state
/// (<c>UP</c> is the administrative state, <c>LOWER_UP</c> the carrier, see <see cref="IpLinkParser"/>).
/// </para>
/// <para>
/// <b>Writes.</b> <see cref="SetAdmin"/> runs <c>ip link set dev X up|down</c> and returns only when the command has finished, then throws the snapshot away <em>before it returns</em>: the vendor CLI
/// has not yet printed its prompt, so the next guard or verification read, which can only start after the prompt, always sees the change. The write and the snapshot are guarded by one lock, so a
/// read can never store a snapshot that was taken before a write that finished earlier.
/// </para>
/// <para>
/// <b>Carrier.</b> The carrier of a veth end is its peer's administrative state, so it cannot be given or taken away from the device's own end: <see cref="SetCarrier"/> throws
/// <see cref="NotSupportedException"/>. A test makes a port genuinely operationally down by taking the peer end down on the other node (<see cref="LinkWithPeer"/>), and cannot be fooled by a
/// simulated flag. A change on the peer is not seen until the snapshot expires, which is why the lifetime is short.
/// </para>
/// <para>
/// <b>Blocking.</b> <see cref="IInterfaceState"/> is synchronous because the scripted device answers on a pump thread that has no synchronization context; a bounded blocking call there is safe
/// (<c>HoldLatch</c> is the precedent). Every command runs on the thread pool and is bounded by a time limit; a command that fails, or does not finish, is an exception that ends the shell
/// (the server records it), so a broken lab fails the test loudly instead of being read as a port that does not exist.
/// </para>
/// </remarks>
internal sealed class ContainerLabInterfaceState : IInterfaceState, IKernelLinkText
{
	/// <summary>The default lifetime of the snapshot of the interfaces of the node.</summary>
	public static readonly TimeSpan DefaultSnapshotLifetime = TimeSpan.FromMilliseconds(300);

	private static readonly TimeSpan _defaultExecTimeout = TimeSpan.FromSeconds(25);

	private static readonly Regex _interfaceName = new(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,31}$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

	private readonly Lock _sync = new();

	private readonly KernelExec _exec;

	private readonly TimeProvider _time;

	private readonly TimeSpan _snapshotLifetime;

	private readonly TimeSpan _execTimeout;

	private readonly List<string> _adminWrites = [];

	private readonly List<Waiter> _waiters = [];

	private IReadOnlyDictionary<string, KernelLinkEntry>? _snapshot;

	private long _snapshotTakenAt;

	private int _snapshotReads;

	/// <summary>Initializes a new instance of the <see cref="ContainerLabInterfaceState"/> class.</summary>
	/// <param name="exec">Runs a command inside a node of the lab.</param>
	/// <param name="node">The node whose interfaces are the state (the device).</param>
	/// <param name="time">The clock that ages the snapshot; <see langword="null"/> for the system clock.</param>
	/// <param name="snapshotLifetime">How long a snapshot is used; <see langword="null"/> for <see cref="DefaultSnapshotLifetime"/>. <see cref="TimeSpan.Zero"/> reads the kernel every time.</param>
	/// <param name="execTimeout">The longest one command may take; <see langword="null"/> for 25 seconds, which keeps it under the thirty-second read timeout of <see cref="KernelPortDownFixture"/>.</param>
	public ContainerLabInterfaceState(KernelExec exec, string node, TimeProvider? time = null, TimeSpan? snapshotLifetime = null, TimeSpan? execTimeout = null)
	{
		ArgumentNullException.ThrowIfNull(exec);
		ArgumentException.ThrowIfNullOrWhiteSpace(node);

		_exec = exec;
		Node = node;
		_time = time ?? TimeProvider.System;
		_snapshotLifetime = snapshotLifetime ?? DefaultSnapshotLifetime;
		_execTimeout = execTimeout ?? _defaultExecTimeout;
	}

	/// <summary>Gets the node whose interfaces are the state.</summary>
	public string Node { get; }

	/// <summary>Gets how many times the kernel was asked for the interfaces (a read that was served from the snapshot does not count).</summary>
	public int SnapshotReads
	{
		get { lock (_sync) { return _snapshotReads; } }
	}

	/// <summary>
	/// Gets every change of an administrative state that the state sent to the kernel, in order, as <c>eth1 down</c> / <c>eth1 up</c>: what the node was told, whether or not the interface was
	/// already in that state. A write that failed is not in it.
	/// </summary>
	public IReadOnlyList<string> AdminWrites
	{
		get { lock (_sync) { return [.. _adminWrites]; } }
	}

	/// <inheritdoc/>
	public InterfaceStatus Read(string linuxName)
	{
		ArgumentNullException.ThrowIfNull(linuxName);

		lock (_sync)
		{
			return Snapshot().TryGetValue(linuxName, out KernelLinkEntry? entry) ? entry.Status : InterfaceStatus.Missing;
		}
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">The command failed (the interface does not exist, or the node did not run it).</exception>
	/// <exception cref="TimeoutException">The command did not finish within the time limit.</exception>
	public void SetAdmin(string linuxName, bool adminUp)
	{
		RequireName(linuxName);

		string state = adminUp ? "up" : "down";
		lock (_sync)
		{
			KernelExecResult result;
			try
			{
				result = Run($"ip link set dev {linuxName} {state}");
			}
			finally
			{
				// Whatever happened, what the snapshot says is no longer known to be true: the next read goes to the kernel.
				_snapshot = null;
			}

			if (!result.Succeeded)
			{
				throw new InvalidOperationException($"`ip link set dev {linuxName} {state}` in node {Node} exited with {result.ExitCode}: {result.Text.Trim()}");
			}

			_adminWrites.Add(string.Create(CultureInfo.InvariantCulture, $"{linuxName} {state}"));
		}

		Signal();
	}

	/// <inheritdoc/>
	/// <exception cref="NotSupportedException">Always: a kernel interface has no carrier of its own to give or take away.</exception>
	public void SetCarrier(string linuxName, bool present) =>
		throw new NotSupportedException(
			$"The carrier of {linuxName} cannot be {(present ? "given to" : "taken from")} the device's own end of a kernel link: the carrier of a veth end is the administrative state of its peer. "
			+ "Take the peer end down (or up) on the other node instead, with LinkWithPeer.SetPeerAdminAsync.");

	/// <inheritdoc/>
	public IReadOnlyList<string> ShowLink(string linuxName)
	{
		RequireName(linuxName);

		KernelExecResult result;
		lock (_sync)
		{
			result = Run($"ip link show {linuxName}");
		}

		List<string> lines = [.. result.Text.Split('\n').Select(static line => line.TrimEnd('\r'))];
		while (lines.Count > 0 && lines[^1].Length == 0)
		{
			lines.RemoveAt(lines.Count - 1);
		}

		return lines;
	}

	/// <summary>
	/// Waits until the state has sent a number of changes of one administrative state to the kernel (the write has finished, the vendor CLI has not yet printed its prompt): the event a test reacts to
	/// instead of sleeping, for example by bringing the peer end up while the orchestration is polling for the recovery.
	/// </summary>
	/// <param name="linuxName">The Linux name of the interface.</param>
	/// <param name="adminUp"><see langword="true"/> for a write that brought it up, <see langword="false"/> for one that took it down.</param>
	/// <param name="occurrence">How many such writes must have happened; one by default.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when enough writes have finished; at once when they already have.</returns>
	public Task WaitForAdminWriteAsync(string linuxName, bool adminUp, int occurrence = 1, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(linuxName);
		ArgumentOutOfRangeException.ThrowIfLessThan(occurrence, 1);

		string key = string.Create(CultureInfo.InvariantCulture, $"{linuxName} {(adminUp ? "up" : "down")}");
		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		lock (_sync)
		{
			if (CountOf(key) >= occurrence)
			{
				return Task.CompletedTask;
			}

			_waiters.Add(new Waiter(key, occurrence, completion));
		}

		return completion.Task.WaitAsync(cancellationToken);
	}

	private static void RequireName(string linuxName)
	{
		ArgumentNullException.ThrowIfNull(linuxName);

		// The name goes into a command line of a node: only what a kernel interface name is made of.
		if (!_interfaceName.IsMatch(linuxName))
		{
			throw new ArgumentException($"'{linuxName}' is not an interface name a lab command may carry.", nameof(linuxName));
		}
	}

	private int CountOf(string key) => _adminWrites.Count(write => string.Equals(write, key, StringComparison.Ordinal));

	private void Signal()
	{
		List<Waiter> due = [];
		lock (_sync)
		{
			foreach (Waiter waiter in _waiters.ToArray())
			{
				if (CountOf(waiter.Key) >= waiter.Occurrence)
				{
					due.Add(waiter);
					_ = _waiters.Remove(waiter);
				}
			}
		}

		foreach (Waiter waiter in due)
		{
			_ = waiter.Completion.TrySetResult();
		}
	}

	/// <summary>Returns the snapshot of the interfaces of the node, reading the kernel when there is none or it has outlived its lifetime. The caller holds the lock.</summary>
	private IReadOnlyDictionary<string, KernelLinkEntry> Snapshot()
	{
		if (_snapshot is not null && _time.GetElapsedTime(_snapshotTakenAt) < _snapshotLifetime)
		{
			return _snapshot;
		}

		KernelExecResult result = Run("ip -o link show");
		if (!result.Succeeded)
		{
			throw new InvalidOperationException($"`ip -o link show` in node {Node} exited with {result.ExitCode}: {result.Text.Trim()}");
		}

		IReadOnlyDictionary<string, KernelLinkEntry> parsed = IpLinkParser.Parse(result.Stdout);
		if (parsed.Count == 0)
		{
			// A node always lists at least its loopback: no interface at all is not "the port does not exist", it is a read that went wrong.
			throw new InvalidOperationException($"`ip -o link show` in node {Node} listed no interface: {result.Text.Trim()}");
		}

		_snapshot = parsed;
		_snapshotTakenAt = _time.GetTimestamp();
		_snapshotReads++;
		return parsed;
	}

	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits", Justification = "The scripted device answers synchronously on its pump thread, which has no synchronization context; the command runs on the thread pool and is bounded by a time limit (precedent: HoldLatch blocks that thread the same way).")]
	private KernelExecResult Run(string command)
	{
		using CancellationTokenSource limit = new(_execTimeout);
		try
		{
			return Task.Run(() => _exec(Node, command, limit.Token), limit.Token).GetAwaiter().GetResult();
		}
		catch (OperationCanceledException) when (limit.IsCancellationRequested)
		{
			throw new TimeoutException($"`{command}` in node {Node} did not finish within {_execTimeout.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s.");
		}
		catch (Exception ex) when (ex is not (OutOfMemoryException or TimeoutException))
		{
			throw new InvalidOperationException($"`{command}` in node {Node} failed: {ex.Message}", ex);
		}
	}

	private sealed record Waiter(string Key, int Occurrence, TaskCompletionSource Completion);
}
