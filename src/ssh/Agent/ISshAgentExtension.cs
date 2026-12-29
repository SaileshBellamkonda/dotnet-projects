// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>
/// An extension request that a consumer adds to an agent.
/// </summary>
/// <remarks>
/// <para>
/// The agent lists the names of its extensions when it is asked with <c>query</c>. An implementation is safe to call
/// for several connections at once.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 5.8 and 5.8.1.
/// </para>
/// </remarks>
public interface ISshAgentExtension
{
	/// <summary>Gets the name of the extension.</summary>
	/// <value>A name of the form <c>name@domain</c>. It does not change.</value>
	string Name { get; }

	/// <summary>Handles one request.</summary>
	/// <param name="data">The bytes that follow the name. They are untrusted and valid until the task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the contents of an extension response, or <see langword="null"/>
	/// to answer with plain success.
	/// </returns>
	/// <exception cref="SshException">Thrown to answer with an extension failure.</exception>
	ValueTask<ReadOnlyMemory<byte>?> HandleAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
}
