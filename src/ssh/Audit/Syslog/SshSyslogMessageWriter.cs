// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// Writes audit events as syslog messages.
/// </summary>
/// <remarks>
/// <para>
/// The priority is the facility times 8 plus the severity: 6 for <see cref="SshAuditOutcome.Success"/>, 5 for
/// <see cref="SshAuditOutcome.Failure"/> and 4 for <see cref="SshAuditOutcome.Denied"/>. The timestamp is the time of
/// the event in UTC with six fraction digits, further ones cut. The message identifier is the type of the event. A
/// character of a header field outside U+0021 to U+007E is written as <c>?</c>, and a field is cut to its limit.
/// </para>
/// <para>
/// The structured data holds, in this order, with <c>N</c> the enterprise number:
/// </para>
/// <list type="bullet">
/// <item><description><c>meta</c>: <c>sequenceId</c>;</description></item>
/// <item><description>
/// <c>event@N</c>: <c>outcome</c> and, where the event has them, <c>connection</c>, <c>user</c>, <c>remote</c>,
/// <c>local</c>, <c>method</c>, <c>fingerprint</c>, <c>action</c>, <c>target</c>, <c>reason</c> (the disconnect code),
/// <c>kex</c>, <c>host-key</c>, <c>cipher-c2s</c>, <c>cipher-s2c</c>, <c>mac-c2s</c>, <c>mac-s2c</c>,
/// <c>compression-c2s</c>, <c>compression-s2c</c>, and <c>shortened="true"</c> when a value was cut;
/// </description></item>
/// <item><description><c>properties@N</c>: the properties of the event, when it has any;</description></item>
/// <item><description>
/// <c>chain@N</c>: <c>sequence</c>, <c>previous</c> and <c>digest</c>, the last two in base64, when a link is given.
/// </description></item>
/// </list>
/// <para>
/// Control characters in any value are escaped as <c>SshPeerText.ForLog</c> does, then <c>"</c>, <c>\</c> and <c>]</c>
/// with a backslash. The message part is the byte order mark and, in UTF-8, the type, the outcome and, where known,
/// <c>user=</c> and <c>target=</c>.
/// </para>
/// <para>
/// A message longer than the limit has its longest values cut to one common length, between characters and escapes, the
/// message part with them; the header, the outcome and the link stay. Properties too many to fit even so are left out.
/// A name of a property is written with <c>_</c> for every character a parameter name cannot hold, at most 32 of them.
/// An instance is immutable and safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 5424 sections 6 and 7.3; RFC 5425 section 4.3.1.
/// </para>
/// </remarks>
public sealed class SshSyslogMessageWriter
{
	private const int HOST_LENGTH = 255;
	private const int APPLICATION_LENGTH = 48;
	private const int PROCESS_LENGTH = 128;
	private const int NAME_LENGTH = 32;

	private readonly int _facility;
	private readonly int _limit;
	private readonly string _number;
	private readonly string _origin;

	/// <summary>Initializes a new instance of the <see cref="SshSyslogMessageWriter"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when <see cref="SshSyslogOptions.EnterpriseNumber"/> is not set or another setting cannot be used.
	/// </exception>
	public SshSyslogMessageWriter(SshSyslogOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		SshSyslogSettings.ThrowIfAny(SshSyslogSettings.OfMessage(options), nameof(options));

		_facility = options.Facility;
		_limit = SshSyslogSettings.MessageLimit(options);
		_number = options.EnterpriseNumber.GetValueOrDefault().ToString(CultureInfo.InvariantCulture);
		_origin = $"{Field(options.HostName, HOST_LENGTH)} {Field(options.ApplicationName, APPLICATION_LENGTH)} {Field(options.ProcessId, PROCESS_LENGTH)}";
	}

	/// <summary>Writes one event.</summary>
	/// <param name="auditEvent">The event.</param>
	/// <param name="chain">Its place in the chain, or <see langword="null"/> when no chain is kept.</param>
	/// <param name="sequenceId">The number of the message, from 1, so that a collector sees loss.</param>
	/// <returns>The message, without the framing of a transport.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="auditEvent"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="sequenceId"/> is less than 1.</exception>
	public byte[] Write(SshAuditEvent auditEvent, SshAuditChainLink? chain, int sequenceId)
	{
		ArgumentNullException.ThrowIfNull(auditEvent);
		ArgumentOutOfRangeException.ThrowIfLessThan(sequenceId, 1);

		Parts parts = Take(auditEvent, chain, sequenceId);
		// Gap OPS-G3.
		byte[] whole = Render(parts, int.MaxValue, properties: true, shortened: false);

		if (whole.Length <= _limit)
		{
			return whole;
		}

		bool properties = Render(parts, 0, properties: true, shortened: true).Length <= _limit;
		int low = 0;
		int high = _limit;

		// The longest length the values can be cut to and still fit.
		while (low < high)
		{
			int middle = low + ((high - low + 1) / 2);

			if (Render(parts, middle, properties, shortened: true).Length <= _limit)
			{
				low = middle;
			}
			else
			{
				high = middle - 1;
			}
		}

		return Render(parts, low, properties, shortened: true);
	}

	private static string Field(string value, int length) => value.Length == 0
		? "-"
		: string.Create(Math.Min(value.Length, length), value, static (field, text) =>
		{
			for (int index = 0; index < field.Length; index++)
			{
				field[index] = text[index] is >= '!' and <= '~' ? text[index] : '?';
			}
		});

	// A parameter name takes printable US-ASCII without '=', ']' and '"' (RFC 5424 section 6).
	private static string Name(string name) => name.Length == 0
		? "_"
		: string.Create(Math.Min(name.Length, NAME_LENGTH), name, static (field, text) =>
		{
			for (int index = 0; index < field.Length; index++)
			{
				field[index] = text[index] is >= '!' and <= '~' and not ('=' or ']' or '"') ? text[index] : '_';
			}
		});

	// Longer text than a message can hold is not worth escaping; what is left is still too long, so it gets cut.
	private string Plain(string text) => SshPeerText.ForLog(text.Length > _limit ? text[.._limit] : text);

	private byte[] Value(string text) => Encoding.UTF8.GetBytes(Plain(text)
		.Replace("\\", "\\\\", StringComparison.Ordinal)
		.Replace("\"", "\\\"", StringComparison.Ordinal)
		.Replace("]", "\\]", StringComparison.Ordinal));

	// Ends before the length, without splitting an escaped pair or a UTF-8 sequence.
	private static ReadOnlySpan<byte> Cut(byte[] value, int length)
	{
		if (value.Length <= length)
		{
			return value;
		}

		int end = 0;

		while (true)
		{
			byte first = value[end];
			int unit = first == (byte)'\\' ? 2 : first < 0x80 ? 1 : first < 0xE0 ? 2 : first < 0xF0 ? 3 : 4;

			if (end + unit > length)
			{
				return value.AsSpan(0, end);
			}

			end += unit;
		}
	}

	// Gap OPS-G4.
	private Parts Take(SshAuditEvent auditEvent, SshAuditChainLink? chain, int sequenceId)
	{
		int severity = auditEvent.Outcome switch
		{
			SshAuditOutcome.Success => 6,
			SshAuditOutcome.Failure => 5,
			_ => 4,
		};
		string outcome = auditEvent.Outcome switch
		{
			SshAuditOutcome.Success => "success",
			SshAuditOutcome.Failure => "failure",
			_ => "denied",
		};
		string head = string.Create(
			CultureInfo.InvariantCulture,
			$"<{(_facility * 8) + severity}>1 {auditEvent.Time.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'} {_origin} {Field(auditEvent.Type, NAME_LENGTH)} [meta sequenceId=\"{sequenceId}\"][event@{_number} outcome=\"{outcome}\"");

		SshNegotiatedAlgorithms? algorithms = auditEvent.Algorithms;
		(string Name, string? Value)[] known =
		[
			("connection", auditEvent.ConnectionId),
			("user", auditEvent.UserName),
			("remote", auditEvent.RemoteEndPoint?.ToString()),
			("local", auditEvent.LocalEndPoint?.ToString()),
			("method", auditEvent.Method),
			("fingerprint", auditEvent.KeyFingerprint),
			("action", auditEvent.Action),
			("target", auditEvent.Target),
			("reason", auditEvent.DisconnectReason is { } reason ? ((int)reason).ToString(CultureInfo.InvariantCulture) : null),
			("kex", algorithms?.KeyExchange),
			("host-key", algorithms?.HostKey),
			("cipher-c2s", algorithms?.CipherClientToServer),
			("cipher-s2c", algorithms?.CipherServerToClient),
			("mac-c2s", algorithms?.MacClientToServer),
			("mac-s2c", algorithms?.MacServerToClient),
			("compression-c2s", algorithms?.CompressionClientToServer),
			("compression-s2c", algorithms?.CompressionServerToClient),
		];

		string text = $"{Plain(auditEvent.Type)} {outcome}"
			+ (auditEvent.UserName is { } user ? $" user={Plain(user)}" : string.Empty)
			+ (auditEvent.Target is { } target ? $" target={Plain(target)}" : string.Empty);

		return new Parts(
			Encoding.ASCII.GetBytes(head),
			[.. known.Where(static item => item.Value is not null).Select(item => (item.Name, Value(item.Value!)))],
			[.. auditEvent.Properties.Select(property => (Name(property.Key), Value(property.Value)))],
			chain is null
				? []
				: Encoding.ASCII.GetBytes(string.Create(
					CultureInfo.InvariantCulture,
					$"[chain@{_number} sequence=\"{auditEvent.Sequence}\" previous=\"{Convert.ToBase64String(chain.PreviousDigest.Span)}\" digest=\"{Convert.ToBase64String(chain.Digest.Span)}\"]")),
			Encoding.UTF8.GetBytes(text));
	}

	private byte[] Render(Parts parts, int length, bool properties, bool shortened)
	{
		ArrayBufferWriter<byte> output = new(1024);
		output.Write(parts.Head);
		Parameters(output, parts.Event, length);
		output.Write(shortened ? " shortened=\"true\"]"u8 : "]"u8);

		if (properties && parts.Properties.Length > 0)
		{
			output.Write(Encoding.ASCII.GetBytes($"[properties@{_number}"));
			Parameters(output, parts.Properties, length);
			output.Write("]"u8);
		}

		output.Write(parts.Chain);

		// The byte order mark says that the message part is UTF-8 (RFC 5424 section 6.4).
		output.Write(" \uFEFF"u8);
		output.Write(Cut(parts.Message, length));

		return output.WrittenSpan.ToArray();
	}

	private static void Parameters(ArrayBufferWriter<byte> output, (string Name, byte[] Value)[] parameters, int length)
	{
		foreach ((string name, byte[] value) in parameters)
		{
			output.Write(" "u8);
			output.Write(Encoding.ASCII.GetBytes(name));
			output.Write("=\""u8);
			output.Write(Cut(value, length));
			output.Write("\""u8);
		}
	}

	// A message before it is cut to the limit: what never changes as bytes, the values apart.
	private sealed record Parts(
		byte[] Head,
		(string Name, byte[] Value)[] Event,
		(string Name, byte[] Value)[] Properties,
		byte[] Chain,
		byte[] Message);
}
