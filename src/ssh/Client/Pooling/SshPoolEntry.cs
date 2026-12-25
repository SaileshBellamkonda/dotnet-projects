// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Connection;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// What a pooled connection is told apart by: the identity, its parts taken as the same instances, and the settings of
/// the client that were read for it.
/// </summary>
/// <remarks>
/// The record equality of the identity would ask a connector whether it equals another, so it is not used: two
/// objects are never one here. Specification: none (GoldBull design).
/// </remarks>
internal readonly record struct SshPoolKey(SshConnectionIdentity Identity, SshClientSettings Settings)
{
	public bool SameIdentity(SshPoolKey other) =>
		string.Equals(Identity.HostName, other.Identity.HostName, StringComparison.Ordinal)
		&& Identity.Port == other.Identity.Port
		&& string.Equals(Identity.UserName, other.Identity.UserName, StringComparison.Ordinal)
		&& ReferenceEquals(Identity.Credentials, other.Identity.Credentials)
		&& ReferenceEquals(Identity.HostTrust, other.Identity.HostTrust)
		&& ReferenceEquals(Identity.CarrierConnector, other.Identity.CarrierConnector);

	// Settings that changed are new objects, even when they say the same.
	public bool Serves(SshPoolKey wanted) =>
		SameIdentity(wanted)
		&& ReferenceEquals(Settings.Limits, wanted.Settings.Limits)
		&& ReferenceEquals(Settings.Authentication, wanted.Settings.Authentication)
		&& ReferenceEquals(Settings.Keepalive, wanted.Settings.Keepalive);
}

/// <summary>The making again of one lost connection.</summary>
internal sealed class SshPoolRestore(SshPoolKey key, long unusedSince)
{
	public SshPoolKey Key => key;

	/// <summary>Gets the timestamp since which nobody used what was lost.</summary>
	public long UnusedSince => unusedSince;

	/// <summary>Gets the host keys of what was lost, which a connect in its place is held to.</summary>
	public List<SshPublicKey> HostKeys { get; } = [];

	/// <summary>
	/// Gets or sets a value indicating whether a key was refused, so that the keys are held until a connect succeeds.
	/// </summary>
	public bool KeepsKeys { get; set; }
}

/// <summary>One connection of a pool, being made or made. The pool's lock guards it.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The pool releases both when it retires the entry.")]
internal sealed class SshPoolEntry(SshPoolKey key)
{
	public SshPoolKey Key => key;

	/// <summary>Gets what gives up the connect.</summary>
	public CancellationTokenSource Connecting { get; } = new();

	/// <summary>Gets or sets the connection; <see langword="null"/> while it is made.</summary>
	public ISshConnection? Connection { get; set; }

	/// <summary>Gets or sets how many leases and channels hold a place.</summary>
	public int Places { get; set; }

	/// <summary>Gets or sets how many places the server was found to give a channel to.</summary>
	public int ChannelPlaces { get; set; } = int.MaxValue;

	/// <summary>Gets or sets how many waiters were counted on it, while it is made.</summary>
	public int Promised { get; set; }

	public bool Lent { get; set; }

	/// <summary>Gets or sets a value indicating whether those served now waited for this connection to be made.</summary>
	public bool JustMade { get; set; }

	public bool Retired { get; set; }

	/// <summary>Gets the host keys an unknown key has to be one of; empty when nothing was lost.</summary>
	public List<SshPublicKey> Pinned { get; } = [];

	/// <summary>Gets the attempt that makes this connection in place of a lost one; no caller has to wait for it.</summary>
	public SshPoolRestore? Restore { get; init; }

	public DateTimeOffset Established { get; set; }

	public DateTimeOffset LastUsed { get; set; }

	/// <summary>Gets or sets the timestamp since which no place was taken.</summary>
	public long IdleSince { get; set; }

	public ITimer? IdleTimer { get; set; }
}

/// <summary>One caller that waits for a place. The pool's lock guards it.</summary>
internal sealed class SshPoolWaiter(SshPoolKey key, bool forChannel)
{
	public SshPoolKey Key => key;

	public bool ForChannel => forChannel;

	public TaskCompletionSource<SshPoolEntry> Granted { get; private set; } = NewGrant();

	/// <summary>Gets the ambient values of the caller, which a connect made for it runs with.</summary>
	/// <remarks>Credentials can come from them, and a connect is often started on another caller's thread.</remarks>
	public ExecutionContext? Context { get; } = ExecutionContext.Capture();

	public LinkedListNode<SshPoolWaiter>? Node { get; set; }

	/// <summary>Gets or sets the connection being made that this caller is counted on.</summary>
	public SshPoolEntry? Awaits { get; set; }

	/// <summary>Gets or sets a value indicating whether the granted connection had served before.</summary>
	public bool Reused { get; set; }

	/// <summary>Gets or sets a value indicating whether the host key of the granted connection was verified just now.</summary>
	public bool Verified { get; set; }

	public ITimer? Timer { get; set; }

	public bool Expired { get; set; }

	/// <summary>Gets the connections that refused this caller a channel.</summary>
	public HashSet<SshPoolEntry> Excluded { get; } = [];

	public SshChannelOpenException? Refusal { get; set; }

	private static TaskCompletionSource<SshPoolEntry> NewGrant() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Makes the waiter ready to wait once more.</summary>
	public void Again()
	{
		Granted = NewGrant();
		Awaits = null;
		Expired = false;
	}
}
