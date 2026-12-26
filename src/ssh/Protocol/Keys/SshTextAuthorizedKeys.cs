// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>Reads the lines of a text <c>authorized_keys</c> file.</summary>
/// <remarks>
/// <para>
/// A line holds optional options, the key type, the key in base64 and an optional comment. An option the server does not
/// support, or one that is not well formed, rejects the whole line: nothing that restricts a key is ignored. The
/// supported options and what each becomes are listed in <c>docs/dev/ssh/key-formats.md</c>.
/// </para>
/// <para>
/// Specification: <see href="https://manpages.debian.org/bookworm/openssh-server/sshd.8.en.html">the sshd manual
/// page</see>, section "AUTHORIZED_KEYS FILE FORMAT".
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshTextAuthorizedKeys
{
	/// <summary>The most bytes a line has without its line end.</summary>
	public const int MAXIMUM_LINE_LENGTH = 8192;

	/// <summary>The variable that holds what the client asked to run, where the command of a key runs in its place.</summary>
	public const string ORIGINAL_COMMAND_VARIABLE = "SSH_ORIGINAL_COMMAND";

	private const string PERMIT_OPEN = "permitopen";
	private const string PERMIT_LISTEN = "permitlisten";

	private static readonly FrozenSet<string> _flags = FrozenSet.ToFrozenSet(
		[
			"restrict", "no-pty", "pty", "no-agent-forwarding", "agent-forwarding", "no-port-forwarding", "port-forwarding",
			"no-x11-forwarding", "x11-forwarding", "no-user-rc", "user-rc",
		],
		StringComparer.OrdinalIgnoreCase);

	private static readonly FrozenSet<string> _valued = FrozenSet.ToFrozenSet(
		["command", "from", "expiry-time", PERMIT_OPEN, PERMIT_LISTEN],
		StringComparer.OrdinalIgnoreCase);

	/// <summary>Reads one line.</summary>
	/// <param name="line">The line without its line feed; a carriage return at its end is ignored.</param>
	/// <param name="reason">Why the line is rejected, or <see langword="null"/>.</param>
	/// <param name="options">
	/// The key types and the clock, whose local time zone an <c>expiry-time</c> without <c>Z</c> is in;
	/// <see langword="null"/> for the defaults.
	/// </param>
	/// <returns>
	/// The key with its restrictions as attributes, or <see langword="null"/> for a line that gives none: an empty line, a
	/// comment, a key of a type that is not in <see cref="SshKeyStoreOptions.KeyTypes"/>, or a rejected line.
	/// </returns>
	public static SshAuthorizedKey? ParseLine(ReadOnlySpan<byte> line, out string? reason, SshKeyStoreOptions? options = null)
	{
		options ??= new SshKeyStoreOptions();
		reason = null;

		if (line is [.., (byte)'\r'])
		{
			line = line[..^1];
		}

		ReadOnlySpan<byte> content = line.TrimStart((byte)' ');

		if (content.IsEmpty || content[0] == '#')
		{
			return null;
		}

		if (line.Length > MAXIMUM_LINE_LENGTH)
		{
			reason = $"The line is longer than {MAXIMUM_LINE_LENGTH.ToString(CultureInfo.InvariantCulture)} bytes.";

			return null;
		}

		ReadOnlySpan<char> rest = Encoding.UTF8.GetString(content);
		string? optionField = null;

		if (!TryTakeField(ref rest, out string first))
		{
			reason = "A quoted value does not end.";

			return null;
		}

		string type = first;

		// A line without options begins with a key type: one the library has, or one that the body after it names.
		if (!IsSupported(first, options) && !IsNamedByBody(first, rest))
		{
			optionField = first;

			if (!TryTakeField(ref rest, out type) || type.Length == 0)
			{
				reason = "The options are not followed by a key type and a key.";

				return null;
			}
		}

		if (!IsSupported(type, options))
		{
			return null;
		}

		_ = TryTakeField(ref rest, out string body);

		// The decoder of base64 passes over tabs and line ends, which would make one field of what the format keeps apart.
		if (body.AsSpan().ContainsAny('\t', '\r') || ReadKey(type, body, options) is not SshPublicKey key)
		{
			reason = $"The line holds no acceptable '{type}' key.";

			return null;
		}

		return Restricted(key, optionField, rest.Trim().ToString(), options.TimeProvider, out reason);
	}

	/// <summary>Says whether a line holds a key, whatever its options are, so that a removal leaves no copy of it.</summary>
	internal static bool HoldsKey(ReadOnlySpan<byte> line, byte[] blob)
	{
		ReadOnlySpan<char> rest = Encoding.UTF8.GetString(line).AsSpan().Trim();

		if (rest.IsEmpty || rest[0] == '#')
		{
			return false;
		}

		// A field that begins a quote that does not end is split at its spaces instead.
		while (!rest.IsEmpty)
		{
			if (!TryTakeField(ref rest, out string field))
			{
				return Encoding.UTF8.GetString(line).Split(' ').Any(part => Matches(part, blob));
			}

			if (Matches(field, blob))
			{
				return true;
			}
		}

		return false;
	}

	// The whole field, as a decoder that passes over tabs and line ends reads it, and each part of it that another reader
	// could take for a field of its own.
	private static bool Matches(string field, byte[] blob) =>
		IsKey(field, blob)
		|| field.Split('\t').Any(part => IsKey(part, blob))
		|| field.Split('\t', '\r', '"', ',').Any(part => IsKey(part, blob));

	private static bool IsKey(string field, byte[] blob)
	{
		byte[] decoded = new byte[field.Length];

		return Convert.TryFromBase64String(field, decoded, out int length) && decoded.AsSpan(0, length).SequenceEqual(blob);
	}

	// A field ends at a space that is not inside double quotes.
	private static bool TryTakeField(ref ReadOnlySpan<char> rest, out string field)
	{
		rest = rest.TrimStart(' ');
		bool quoted = false;
		int end = 0;

		while (end < rest.Length && (quoted || rest[end] != ' '))
		{
			if (quoted && rest[end] == '\\' && end + 1 < rest.Length && rest[end + 1] == '"')
			{
				end++;
			}
			else if (rest[end] == '"')
			{
				quoted = !quoted;
			}

			end++;
		}

		field = rest[..end].ToString();
		rest = rest[end..];

		return !quoted;
	}

	private static bool IsSupported(string type, SshKeyStoreOptions options) => options.KeyTypes.Any(one => one.Name == type);

	private static bool IsNamedByBody(string type, ReadOnlySpan<char> rest)
	{
		_ = TryTakeField(ref rest, out string body);
		byte[] blob = new byte[body.Length];

		return Convert.TryFromBase64String(body, blob, out int length)
			&& SshKeyEncoding.ReadPublicKey(blob.AsMemory(0, length))?.KeyType == type;
	}

	private static SshPublicKey? ReadKey(string type, string body, SshKeyStoreOptions options)
	{
		byte[] blob = new byte[body.Length];

		if (!Convert.TryFromBase64String(body, blob, out int length)
			|| SshKeyEncoding.ReadPublicKey(blob.AsMemory(0, length)) is not SshPublicKey key)
		{
			return null;
		}

		return key.KeyType == type && SshStoreMembers.IsValid(key, options.KeyTypes) ? key : null;
	}

	private static SshAuthorizedKey? Restricted(SshPublicKey key, string? optionField, string comment, TimeProvider time, out string? reason)
	{
		HashSet<string> flags = new(StringComparer.Ordinal);
		List<string> opens = [];
		List<string> listens = [];
		string? command = null;
		string? from = null;
		DateTimeOffset? expires = null;

		if (optionField is not null)
		{
			int position = 0;

			do
			{
				if (!TryTakeOption(optionField, ref position, out string written, out string? value))
				{
					reason = "The options are not well formed.";

					return null;
				}

				// Option names are read whatever their case, and judged as this class writes them.
				bool valued = _valued.TryGetValue(written, out string? name);

				if (!valued && !_flags.TryGetValue(written, out name))
				{
					reason = $"The option '{written}' is not supported.";

					return null;
				}

				if (valued != (value is not null))
				{
					reason = $"The option '{name}' {(valued ? "needs a" : "takes no")} value.";

					return null;
				}

				if (!flags.Add(name!) && name is not (PERMIT_OPEN or PERMIT_LISTEN))
				{
					reason = $"The option '{name}' is repeated.";

					return null;
				}

				if (value is not null && !TryApply(name!, value, time, ref command, ref from, ref expires, opens, listens))
				{
					reason = $"The value of the option '{name}' is not supported.";

					return null;
				}
			}
			while (position < optionField.Length);

			// A comma at the end names one more option, which is missing.
			if (optionField[^1] == ',')
			{
				reason = "The options are not well formed.";

				return null;
			}
		}

		reason = null;
		List<SshAuthorizedKeyOption> attributes = [];

		void Restrict(string name, string value = "") => attributes.Add(new SshAuthorizedKeyOption(name, value, IsCritical: true));

		// An explicit refusal wins over what lifts one that restrict set.
		bool Refused(string lifting) => flags.Contains("no-" + lifting) || (flags.Contains("restrict") && !flags.Contains(lifting));

		if (command is not null)
		{
			Restrict("command-override", command);
		}

		if (from is not null)
		{
			Restrict("from", from);
		}

		if (Refused("pty"))
		{
			Restrict(SshAuthorizedKeyOption.NO_TERMINAL);
		}

		if (Refused("agent-forwarding"))
		{
			Restrict("agent");
		}

		if (Refused("x11-forwarding"))
		{
			Restrict("x11");
		}

		if (Refused("port-forwarding"))
		{
			Restrict("port-forward");
			Restrict("reverse-forward");
		}

		if (opens.Count > 0)
		{
			Restrict(SshAuthorizedKeyOption.PERMIT_OPEN, string.Join(',', opens));
		}

		if (listens.Count > 0)
		{
			Restrict(SshAuthorizedKeyOption.PERMIT_LISTEN, string.Join(',', listens));
		}

		if (comment.Length > 0)
		{
			attributes.Add(new SshAuthorizedKeyOption("comment", comment, IsCritical: false));
		}

		return new SshAuthorizedKey { Key = key, Options = attributes, Expires = expires };
	}

	// name or name="value", with \" for a quote inside the value, up to and including the comma that follows.
	private static bool TryTakeOption(string field, ref int position, out string name, out string? value)
	{
		int start = position;
		value = null;

		while (position < field.Length && (char.IsAsciiLetterOrDigit(field[position]) || field[position] == '-'))
		{
			position++;
		}

		name = field[start..position];

		if (name.Length == 0)
		{
			return false;
		}

		if (position < field.Length && field[position] == '=')
		{
			if (++position >= field.Length || field[position] != '"')
			{
				return false;
			}

			StringBuilder text = new();

			for (position++; position < field.Length && field[position] != '"'; position++)
			{
				if (field[position] == '\\' && position + 1 < field.Length && field[position + 1] == '"')
				{
					position++;
				}

				// A replacement character stands for bytes that are not UTF-8.
				if (char.IsControl(field[position]) || field[position] == '\uFFFD')
				{
					return false;
				}

				_ = text.Append(field[position]);
			}

			if (position >= field.Length)
			{
				return false;
			}

			position++;
			value = text.ToString();
		}

		if (position == field.Length)
		{
			return true;
		}

		return field[position++] == ',';
	}

	private static bool TryApply(
		string name,
		string value,
		TimeProvider time,
		ref string? command,
		ref string? from,
		ref DateTimeOffset? expires,
		List<string> opens,
		List<string> listens)
	{
		switch (name)
		{
			case "command":
				command = value;

				return value.Length > 0;

			case "from":
				from = value;

				return value.Split(',').All(IsAddress);

			case "expiry-time":
				expires = ParseTime(value, time.LocalTimeZone);

				return expires is not null;

			case PERMIT_OPEN:
				opens.Add(value);

				return IsPair(value, hostRequired: true);

			default:
				listens.Add(value);

				return IsPair(value, hostRequired: false);
		}
	}

	// A literal address, or a network as address/length with no bit set beyond the length. Nothing else: no names, no
	// wildcards and no negations.
	private static bool IsAddress(string entry)
	{
		int slash = entry.IndexOf('/', StringComparison.Ordinal);
		string written = slash < 0 ? entry : entry[..slash];

		if (!IPAddress.TryParse(written, out IPAddress? address) || written.Contains('%', StringComparison.Ordinal))
		{
			return false;
		}

		// The framework also reads short, octal and hexadecimal forms of an IPv4 address.
		if (address.AddressFamily == AddressFamily.InterNetwork ? address.ToString() != written : written.Contains('[', StringComparison.Ordinal))
		{
			return false;
		}

		return slash < 0 || (IPNetwork.TryParse(entry, out IPNetwork network) && network.BaseAddress.Equals(address));
	}

	private static DateTimeOffset? ParseTime(string value, TimeZoneInfo local)
	{
		bool utc = value.EndsWith('Z');
		ReadOnlySpan<char> digits = utc ? value.AsSpan(0, value.Length - 1) : value;
		string? format = digits.Length switch
		{
			8 => "yyyyMMdd",
			12 => "yyyyMMddHHmm",
			14 => "yyyyMMddHHmmss",
			_ => null,
		};

		if (format is null
			|| digits.ContainsAnyExceptInRange('0', '9')
			|| !DateTime.TryParseExact(digits, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime time))
		{
			return null;
		}

		// Of a time that the clock shows twice, the first one is meant, so that no key lives longer than written.
		TimeSpan offset = utc ? TimeSpan.Zero
			: local.IsAmbiguousTime(time) ? local.GetAmbiguousTimeOffsets(time).Max()
			: local.GetUtcOffset(time);

		// The first and the last day of the calendar have no instant in every zone.
		return time.Ticks - offset.Ticks is >= 0 and long ticks && ticks <= DateTime.MaxValue.Ticks
			? new DateTimeOffset(ticks, TimeSpan.Zero)
			: null;
	}

	// host:port, an IPv6 address in square brackets; a listener may name a port alone. No wildcards.
	private static bool IsPair(string value, bool hostRequired)
	{
		int colon = value.LastIndexOf(':');

		if (colon < 0)
		{
			return !hostRequired && IsPort(value);
		}

		ReadOnlySpan<char> host = value.AsSpan(0, colon);

		if (!IsPort(value.AsSpan(colon + 1)) || host.IsEmpty)
		{
			return false;
		}

		if (host is ['[', .. var inner, ']'])
		{
			return IPAddress.TryParse(inner, out IPAddress? address) && address.AddressFamily == AddressFamily.InterNetworkV6
				&& !inner.Contains('%');
		}

		foreach (char one in host)
		{
			if (!char.IsAsciiLetterOrDigit(one) && one is not ('.' or '-' or '_'))
			{
				return false;
			}
		}

		return true;
	}

	private static bool IsPort(ReadOnlySpan<char> value) =>
		int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int port) && port is > 0 and <= IPEndPoint.MaxPort;
}
