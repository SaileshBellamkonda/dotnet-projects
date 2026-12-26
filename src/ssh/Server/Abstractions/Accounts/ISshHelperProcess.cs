// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>A further process of this program that does one thing for the server, and the channel to it.</summary>
/// <remarks>
/// <para>
/// Disposing of it closes the channel and returns without waiting for the process, which is killed when it does not end
/// within a short time. A process that waits for a device or a file system may not end even then; <see cref="Exited"/>
/// says when it has.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
public interface ISshHelperProcess : IAsyncDisposable
{
	/// <summary>Gets the channel to the process.</summary>
	/// <value>What is written is read by its <see cref="ISshHelperProcessRole"/>, and the other way round.</value>
	Stream Channel { get; }

	/// <summary>Gets the end of the process.</summary>
	/// <value>Completes when the process is gone, whether or not anybody disposed of it.</value>
	Task Exited { get; }

	/// <summary>Gets the process identifier.</summary>
	/// <value>0 when it is not known; meaningful only while <see cref="Exited"/> has not completed.</value>
	int ProcessId => 0;

	/// <summary>Ends the process at once.</summary>
	void Kill();
}
