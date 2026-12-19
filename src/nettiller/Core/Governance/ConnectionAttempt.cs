// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What an <see cref="IConnectionGuard"/> is told about a connection attempt: the call it is for, the device, the credential domain, the number of the attempt and a fingerprint of the credentials that will be used.
/// </summary>
/// <remarks>
/// <para>
/// The client builds one for every attempt, after the lease of the device is taken and before the transport is created. <see cref="Operation"/> holds the device (<see cref="PolicyContext.Identity"/>,
/// <see cref="PolicyContext.DeviceKey"/>, <see cref="PolicyContext.Host"/> and <see cref="PolicyContext.Port"/>), the device type (<see cref="PolicyContext.DeviceType"/>, the base key of the platform, the same for every
/// session protocol), the credential domain (<see cref="PolicyContext.CredentialDomain"/>), the kind of call (probes and detections included) and the actor. The same instance goes to every guard of the chain, and to
/// <see cref="IConnectionGuard.ObserveAsync"/> of the guards that allowed the attempt.
/// </para>
/// <para>
/// <b>The fingerprint.</b> <see cref="CredentialFingerprint"/> lets a guard tell credentials apart without ever seeing them: it is a keyed hash of the user name, the password, the enable secret and the key material of the
/// connection, the same hash that tells the credentials of a pooled session apart, and it is computed whether or not the client keeps a session pool. The key is random, held in memory, shared by every credential domain of the process
/// and never leaves it, so equal credentials give equal fingerprints in every domain for as long as the process runs, a changed secret gives another one, and the text cannot be matched to a password offline. It is not stable
/// across restarts: a guard keeps it in memory, or hashes it again before it stores it. Do not log it.
/// </para>
/// <para>
/// <b>The attempts.</b> With a connect retry policy that allows more than one attempt (<see cref="IConnectRetryPolicy.MaxAttempts"/> above one), a call that fails to connect with a transient failure is attempted again, and a guard is asked for each attempt:
/// <see cref="Number"/> counts them from one, and <see cref="MaxAttempts"/> is the most the retry policy allows. A connection that is not repeated (a transfer, or a client with one attempt) is attempt 1 of 1. A session that a
/// pool hands out again is not a connect, and no guard is asked about it.
/// </para>
/// <para>The type prints no member: <see cref="ToString"/> shows the kind and the number only.</para>
/// </remarks>
/// <seealso cref="IConnectionGuard"/>
public sealed class ConnectionAttempt
{
	/// <summary>Gets the call that the connection is opened for.</summary>
	/// <value>The context of the call: kind, device, device type, credential domain, transport and actor.</value>
	public required PolicyContext Operation { get; init; }

	/// <summary>Gets the number of the attempt.</summary>
	/// <value>One for the first attempt of a connect, two for the first repeat, and so on, up to <see cref="MaxAttempts"/>.</value>
	public required int Number { get; init; }

	/// <summary>Gets the most attempts the connect makes.</summary>
	/// <value>The maximum of the connect retry policy of the credential domain, or one for a connect that is not repeated.</value>
	public required int MaxAttempts { get; init; }

	/// <summary>Gets what the connection is for.</summary>
	/// <value>A session with a shell, the connection that carries the bytes of a file transfer, or the connection of a protocol endpoint.</value>
	public required ConnectionPurpose Purpose { get; init; }

	/// <summary>Gets the fingerprint of the credentials of the connection.</summary>
	/// <value>An opaque text; see the remarks of <see cref="ConnectionAttempt"/> for what it is and how long it lasts.</value>
	public required string CredentialFingerprint { get; init; }

	/// <summary>Gets the key of the endpoint protocol that the attempt connects.</summary>
	/// <value>The key of the <see cref="PolicyContext.Protocol"/> of the call, or <see langword="null"/> for a command-line session and for a file transfer.</value>
	/// <remarks>A guard that judges a device by protocol leaves a <see langword="null"/> value out of its key, so a command-line attempt is judged by the same key as before the endpoints existed.</remarks>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public string? Protocol { get; init; }

	/// <inheritdoc/>
	public override string ToString() => $"ConnectionAttempt {{ {Operation.Kind}, {Number} of {MaxAttempts} }}";
}
