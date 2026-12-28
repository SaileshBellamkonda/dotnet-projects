// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Collections.Immutable;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>What the network process measured of a channel or of a session, which the monitor passes on as said by it.</summary>
/// <remarks>
/// <para>
/// The sender is assumed to be hostile, so nothing here is a text of its own: each value is a place in a list of this
/// library, which also bounds how many series a metric can get, and the duration is cut to a day.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshMonitorSpan : SshMonitorMessage
{
	/// <summary>The error type of one that succeeded.</summary>
	public const byte NO_ERROR = 0;

	private const ulong LONGEST_MICROSECONDS = 24UL * 60 * 60 * 1_000_000;

	private static readonly ImmutableArray<string> ChannelTypes = ["other", SshChannelTypes.SESSION, "x11", "forwarded-tcpip", "direct-tcpip"];

	private static readonly ImmutableArray<string> SessionRequests =
		[SshSessionRequestNames.SHELL, SshSessionRequestNames.EXEC, SshSessionRequestNames.SUBSYSTEM];

	// The first place is no error, the second what is in no other.
	private static readonly ImmutableArray<string?> ErrorTypes =
	[
		null,
		"other",
		SshServerOperation.REFUSED,
		typeof(InvalidOperationException).FullName,
		typeof(ArgumentException).FullName,
		typeof(NotSupportedException).FullName,
		typeof(TimeoutException).FullName,
		typeof(OperationCanceledException).FullName,
		typeof(IOException).FullName,
		typeof(SshException).FullName,
		typeof(SshDisconnectedException).FullName,
		typeof(SshChannelOpenException).FullName,
	];

	private static readonly FrozenDictionary<string, byte> Errors = ErrorTypes.Index()
		.Where(static entry => entry.Item is not null)
		.ToFrozenDictionary(static entry => entry.Item!, static entry => (byte)entry.Index, StringComparer.Ordinal);

	public override SshMonitorMessageType Type => SshMonitorMessageType.Span;

	/// <summary>Gets or sets whether a session was measured; otherwise a channel.</summary>
	public bool Session { get; set; }

	public byte Value { get; set; }

	public byte Error { get; set; }

	/// <summary>Gets or sets the disconnect reason of a failure, or 0.</summary>
	public uint Reason { get; set; }

	public ulong Microseconds { get; set; }

	/// <summary>Gets the channel type or the request name that <see cref="Value"/> stands for.</summary>
	public string ValueName => Names(Session)[Value];

	/// <summary>Gets the error type that <see cref="Error"/> stands for, or <see langword="null"/>.</summary>
	public string? ErrorName => ErrorTypes[Error];

	/// <summary>Gets how long it took.</summary>
	public TimeSpan Duration => TimeSpan.FromMicroseconds(Math.Min(Microseconds, LONGEST_MICROSECONDS));

	/// <summary>Puts a measured operation into the values of the message.</summary>
	/// <returns>The message, or <see langword="null"/> for a value that is in no list.</returns>
	public static SshMonitorSpan? Of(bool session, string value, string? errorType, uint reason, TimeSpan duration)
	{
		int place = Names(session).IndexOf(value);

		return place < 0
			? null
			: new SshMonitorSpan
			{
				Session = session,
				Value = (byte)place,
				Error = errorType is null ? NO_ERROR : Errors.GetValueOrDefault(errorType, (byte)1),
				Reason = reason,
				Microseconds = (ulong)Math.Clamp(duration.TotalMicroseconds, 0, LONGEST_MICROSECONDS),
			};
	}

	public override void Serialize(SshMonitorWire wire)
	{
		Session = wire.Boolean(Session);
		Value = wire.Byte(Value);
		Error = wire.Byte(Error);
		Reason = wire.UInt32(Reason);
		Microseconds = wire.UInt64(Microseconds);

		if (Value >= Names(Session).Length || Error >= ErrorTypes.Length)
		{
			throw SshMonitorWire.Malformed("A value is in no list.");
		}
	}

	private static ImmutableArray<string> Names(bool session) => session ? SessionRequests : ChannelTypes;
}
