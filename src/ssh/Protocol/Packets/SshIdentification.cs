// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>
/// The identification a side sends before the binary packet protocol starts.
/// </summary>
/// <remarks>
/// <para>
/// The line is <c>SSH-protoversion-softwareversion[ comments]</c> followed by CR LF. An instance made with the
/// constructor is one this library can send: the software version is checked when it is made.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 4.2 and 5.
/// </para>
/// </remarks>
public sealed class SshIdentification
{
	/// <summary>The longest identification line, CR LF included.</summary>
	internal const int MAXIMUM_LINE_LENGTH = 255;

	private const string PREFIX = "SSH-";

	/// <summary>Initializes a new instance of the <see cref="SshIdentification"/> class for protocol version 2.0.</summary>
	/// <param name="softwareVersion">Printable US-ASCII without spaces or <c>-</c>.</param>
	/// <param name="comments">Free text after the software version, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when a part holds a character it cannot hold or the line would be longer than 255 bytes.
	/// </exception>
	public SshIdentification(string softwareVersion, string? comments = null)
	{
		ArgumentException.ThrowIfNullOrEmpty(softwareVersion);

		// Printable US-ASCII, and for the software version no space and no minus sign.
		if (softwareVersion.AsSpan().ContainsAnyExceptInRange('!', '~') || softwareVersion.Contains('-', StringComparison.Ordinal))
		{
			throw new ArgumentException("A software version is printable US-ASCII without spaces or minus signs.", nameof(softwareVersion));
		}

		if (comments is not null && comments.AsSpan().ContainsAnyExceptInRange(' ', '~'))
		{
			throw new ArgumentException("Comments are printable US-ASCII.", nameof(comments));
		}

		SoftwareVersion = softwareVersion;
		Comments = comments;

		if (ToLine().Length + "\r\n".Length > MAXIMUM_LINE_LENGTH)
		{
			throw new ArgumentException($"An identification line is at most {MAXIMUM_LINE_LENGTH} bytes with its CR LF.", nameof(softwareVersion));
		}
	}

	private SshIdentification(string protocolVersion, string softwareVersion, string? comments)
	{
		ProtocolVersion = protocolVersion;
		SoftwareVersion = softwareVersion;
		Comments = comments;
	}

	/// <summary>Gets the protocol version.</summary>
	/// <value>
	/// <c>2.0</c> for an instance made with the constructor. A server's may be <c>1.99</c>, which means 2.0.
	/// </value>
	public string ProtocolVersion { get; } = "2.0";

	/// <summary>Gets the software version.</summary>
	/// <value>What a peer sent, or what was given to the constructor.</value>
	public string SoftwareVersion { get; } = string.Empty;

	/// <summary>Gets the comments.</summary>
	/// <value><see langword="null"/> when the line has none.</value>
	public string? Comments { get; }

	/// <summary>Reads the identification line a peer sent, without its CR LF.</summary>
	/// <remarks>
	/// The character rules of a software version bind the sender only, so a peer's may hold a minus sign.
	/// </remarks>
	/// <param name="line">The line without its CR LF.</param>
	/// <param name="fromServer">Whether a server sent the line, which may then name version 1.99.</param>
	/// <exception cref="SshDisconnectedException">Thrown when the line is not an identification of version 2.0.</exception>
	internal static SshIdentification Parse(ReadOnlySpan<byte> line, bool fromServer = false)
	{
		// Gap TRN-G4.
		if (line.ContainsAnyExceptInRange((byte)' ', (byte)'~'))
		{
			throw Refused(SshDisconnectReason.ProtocolError, "The identification holds a byte that is not printable US-ASCII.");
		}

		string text = Encoding.ASCII.GetString(line);
		int versionEnd = text.StartsWith(PREFIX, StringComparison.Ordinal) ? text.IndexOf('-', PREFIX.Length) : -1;

		if (versionEnd < 0)
		{
			throw Refused(SshDisconnectReason.ProtocolError, "The peer did not send an identification.");
		}

		string protocolVersion = text[PREFIX.Length..versionEnd];

		// Gaps TRN-G3, TRN-G41.
		if (protocolVersion != "2.0" && !(fromServer && protocolVersion == "1.99"))
		{
			throw Refused(SshDisconnectReason.ProtocolVersionNotSupported, "Only protocol version 2.0 is supported.");
		}

		string rest = text[(versionEnd + 1)..];
		int space = rest.IndexOf(' ', StringComparison.Ordinal);
		string softwareVersion = space < 0 ? rest : rest[..space];

		return softwareVersion.Length == 0
			? throw Refused(SshDisconnectReason.ProtocolError, "The identification has no software version.")
			: new SshIdentification(protocolVersion, softwareVersion, space < 0 ? null : rest[(space + 1)..]);
	}

	/// <summary>Returns the identification line without its CR LF.</summary>
	/// <returns>The line, such as <c>SSH-2.0-product_1.0 comments</c>, as the exchange hash takes it.</returns>
	public override string ToString() => ToLine();

	/// <summary>Returns the line without its CR LF, as the exchange hash takes it for this side.</summary>
	internal string ToLine() => Comments is null
		? $"{PREFIX}{ProtocolVersion}-{SoftwareVersion}"
		: $"{PREFIX}{ProtocolVersion}-{SoftwareVersion} {Comments}";

	private static SshDisconnectedException Refused(SshDisconnectReason reason, string message) => new(message) { DisconnectReason = reason };
}
