// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Processes;

/// <summary>A program that <see cref="ProcessRunner"/> had to end refused to be killed and may still run.</summary>
/// <remarks>
/// The system refuses to kill a program that changed to another user, as one that runs through <c>sudo</c> can. Running it
/// again would start a second copy.
/// </remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception has no meaning without a process.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception has no meaning without a process.")]
public sealed class ProcessNotEndedException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="ProcessNotEndedException"/> class.</summary>
	/// <param name="processId">The identifier of the process.</param>
	public ProcessNotEndedException(int processId)
		: base($"The program could not be ended and may still be running (process {processId}).")
		=> ProcessId = processId;

	/// <summary>Gets the identifier of the process.</summary>
	/// <value>The identifier.</value>
	public int ProcessId { get; }
}
