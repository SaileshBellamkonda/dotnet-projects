// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>The text of SFTP packets.</summary>
/// <remarks>
/// <para>
/// A path that is not UTF-8 is not changed into another one: reading it fails, as does writing text that holds half a
/// character. A file name in a reply is the exception, which is read and flagged.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 6 and 7.
/// </para>
/// </remarks>
internal static class SshSftpText
{
	private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	public static void Write(ref SshDataWriter writer, string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		writer.WriteString(Strict.GetBytes(text));
	}

	/// <summary>Reads text that is only shown, where replacing what is not UTF-8 costs nothing.</summary>
	public static string ReadForPeople(ref SshDataReader reader) => Encoding.UTF8.GetString(reader.ReadString());
}
