// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>Masks the secrets of a command line before it is stored.</summary>
/// <remarks>
/// <para>
/// A server asks it about the command of an <c>exec</c> request, and about a command a key forces, before the line goes
/// into an audit event, and with it to every audit sink, into the header of a session recording or into the record of
/// an approval. A client and the broker ask it before they record the command they send or pass on. The command
/// handler, the authorization policies, the approver and the server a command goes to get it as it was.
/// </para>
/// <para>
/// When it throws or returns <see langword="null"/>, none of the line is stored: the text
/// <c>[command not recorded]</c> takes its place. Without a redactor the whole line is stored.
/// </para>
/// <para>
/// It is called from several threads at once and may be asked about one command more than once, so it is to give the
/// same answer for the same line.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshCommandRedactor
{
	/// <summary>Gives the text to store for a command line.</summary>
	/// <param name="command">The command line as the client sent it.</param>
	/// <returns>The line with its secrets masked.</returns>
	string Redact(string command);
}
