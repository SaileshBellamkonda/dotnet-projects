// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Is given what the programs of one connection write, as <see cref="ISshServerSessionOutput"/> hands it out.
/// </summary>
/// <remarks>
/// <para>
/// The calls are made on the path the output takes to the client, and from several channels at once. An implementation
/// is safe for that, copies what it keeps and returns without waiting. One that throws is not called again.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSessionOutputObserver
{
	/// <summary>Takes output of a shell or command: its standard output or its standard error.</summary>
	/// <param name="data">The bytes, which are gone when the call returns.</param>
	void OnOutput(ReadOnlySpan<byte> data);

	/// <summary>Says that the connection has ended, so no more output comes.</summary>
	void OnEnded();
}
