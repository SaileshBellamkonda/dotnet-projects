// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Resume;

/// <summary>
/// A shell or command that outlives the loss of its connection. Disposing it ends it on the server.
/// </summary>
/// <remarks>
/// <para>
/// When the server does not support resume, it behaves as an ordinary session and cannot be resumed.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.
/// </para>
/// </remarks>
public interface ISshResumableSession : IAsyncDisposable
{
	/// <summary>Gets the connection the session is on now.</summary>
	/// <value>Another one after each resume. Its other channels and listeners end with it.</value>
	ISshConnection Connection { get; }

	/// <summary>Gets the input and output of the program.</summary>
	/// <value>
	/// The same stream over every connection: each byte is read once, and what is written while the connection is lost is
	/// sent after the resume.
	/// </value>
	Stream Stream { get; }

	/// <summary>Gets how the program ended.</summary>
	/// <value>A task that completes when the program ends; a lost connection does not complete it.</value>
	Task<SshSessionExit> Completion { get; }

	/// <summary>Gets a value indicating whether the session can be resumed after its connection is lost.</summary>
	/// <value>
	/// <see langword="false"/> where the server does not support it or keeps nothing for this login, where the key
	/// exchange proved no host key, once the server has refused a resume, and once the session is over.
	/// </value>
	bool CanResume { get; }

	/// <summary>Connects again and attaches the program.</summary>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the program is attached.</returns>
	/// <remarks>
	/// It runs a new key exchange, host key check and authentication. It never starts a new shell or command.
	/// </remarks>
	/// <exception cref="SshResumeException">Thrown when the program cannot be attached.</exception>
	ValueTask ResumeAsync(CancellationToken cancellationToken = default);
}
