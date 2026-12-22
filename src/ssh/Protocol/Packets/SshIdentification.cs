// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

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
	/// <summary>Initializes a new instance of the <see cref="SshIdentification"/> class for protocol version 2.0.</summary>
	/// <param name="softwareVersion">Printable US-ASCII without spaces or <c>-</c>.</param>
	/// <param name="comments">Free text after the software version, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when a part holds a character it cannot hold or the line would be longer than 255 bytes.
	/// </exception>
	public SshIdentification(string softwareVersion, string? comments = null) => throw new NotImplementedException();

	/// <summary>Gets the protocol version.</summary>
	/// <value><c>2.0</c> for an instance made with the constructor.</value>
	public string ProtocolVersion { get; } = "2.0";

	/// <summary>Gets the software version.</summary>
	/// <value>What a peer sent, or what was given to the constructor.</value>
	public string SoftwareVersion { get; } = string.Empty;

	/// <summary>Gets the comments.</summary>
	/// <value><see langword="null"/> when the line has none.</value>
	public string? Comments { get; }
}
