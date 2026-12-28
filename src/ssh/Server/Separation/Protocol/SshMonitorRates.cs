// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>A limit: so many requests at once, refilled at so many a second.</summary>
/// <param name="Burst">The requests that may come at once.</param>
/// <param name="PerSecond">The requests that are given back each second.</param>
internal readonly record struct SshMonitorRate(double Burst, double PerSecond);

/// <summary>The rate limits of the requests of one connection, one bucket for each kind.</summary>
/// <remarks>
/// <para>
/// The limits are far above what a client that behaves needs; they bound what a network process that does not can make the
/// monitor do. Stream data is also bounded by the credit the monitor grants.
/// </para>
/// <para>
/// Not safe for concurrent use: the caller holds a lock. Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="time">The clock.</param>
internal sealed class SshMonitorRates(TimeProvider time)
{
	private readonly Dictionary<Kind, (double Left, long Last)> _buckets = [];

	// The requests that share a bucket.
	private enum Kind
	{
		Once,
		KeyExchange,
		ExchangeMessage,
		Authentication,
		Open,
		Request,
		Files,
		Stream,
		Session,
		Keys,
		Proof,
		Report,
		Telemetry,
		Answer,
	}

	/// <summary>Gets the limit of the kind a request is of.</summary>
	/// <param name="type">The type of the request.</param>
	/// <returns>The limit.</returns>
	public static SshMonitorRate LimitOf(SshMonitorMessageType type) => Limit(KindOf(type));

	/// <summary>Takes one request from the bucket of its kind.</summary>
	/// <param name="type">The type of the request.</param>
	/// <returns><see langword="false"/> when the bucket is empty.</returns>
	public bool TryTake(SshMonitorMessageType type)
	{
		Kind kind = KindOf(type);
		SshMonitorRate limit = Limit(kind);
		long now = time.GetTimestamp();
		double left = _buckets.TryGetValue(kind, out (double Left, long Last) bucket)
			? Math.Min(limit.Burst, bucket.Left + time.GetElapsedTime(bucket.Last, now).TotalSeconds * limit.PerSecond)
			: limit.Burst;
		bool taken = left >= 1;
		_buckets[kind] = (taken ? left - 1 : left, now);

		return taken;
	}

	private static Kind KindOf(SshMonitorMessageType type) => type switch
	{
		SshMonitorMessageType.KexInit or SshMonitorMessageType.KexStart => Kind.KeyExchange,
		SshMonitorMessageType.KexMessage => Kind.ExchangeMessage,
		SshMonitorMessageType.AuthBegin or SshMonitorMessageType.AuthKeyQuery or SshMonitorMessageType.AuthPublicKey
			or SshMonitorMessageType.AuthHostBased or SshMonitorMessageType.AuthPassword
			or SshMonitorMessageType.AuthInteractive or SshMonitorMessageType.AuthInteractiveAnswer
			or SshMonitorMessageType.AuthGss or SshMonitorMessageType.AuthCustom => Kind.Authentication,
		SshMonitorMessageType.OpenSession or SshMonitorMessageType.OpenConnect or SshMonitorMessageType.Listen
			or SshMonitorMessageType.CancelListen or SshMonitorMessageType.AgentForward
			or SshMonitorMessageType.X11Forward or SshMonitorMessageType.Authorize or SshMonitorMessageType.ResumableOpen => Kind.Open,
		SshMonitorMessageType.SessionRequest => Kind.Request,
		SshMonitorMessageType.GlobalReply => Kind.Answer,
		SshMonitorMessageType.Sftp => Kind.Files,
		SshMonitorMessageType.Data or SshMonitorMessageType.Credit or SshMonitorMessageType.Close => Kind.Stream,
		SshMonitorMessageType.Attach or SshMonitorMessageType.TransportLost => Kind.Session,
		SshMonitorMessageType.Service => Kind.Keys,
		SshMonitorMessageType.HostKeyProof => Kind.Proof,
		SshMonitorMessageType.Report => Kind.Report,
		SshMonitorMessageType.Span => Kind.Telemetry,
		_ => Kind.Once,
	};

	private static SshMonitorRate Limit(Kind kind) => kind switch
	{
		Kind.KeyExchange => new(32, 2),
		Kind.ExchangeMessage => new(64, 16),
		Kind.Authentication => new(64, 8),
		Kind.Open => new(512, 256),
		Kind.Request => new(512, 256),
		Kind.Files => new(100_000, 50_000),
		Kind.Stream => new(1_000_000, 500_000),
		Kind.Session => new(32, 4),
		Kind.Keys => new(64, 8),
		Kind.Proof => new(4, 0.1),
		Kind.Report => new(128, 16),
		Kind.Telemetry => new(4096, 1024),
		// The monitor bounds these itself: one is taken only for a request that is open, however fast the server asks.
		Kind.Answer => new(double.PositiveInfinity, 0),
		_ => new(2, 0),
	};
}
