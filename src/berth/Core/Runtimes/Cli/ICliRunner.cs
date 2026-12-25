#nullable enable

using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Runs commands. Drivers take this interface, so their tests can check argument lists without an engine.
/// </summary>
internal interface ICliRunner
{
	/// <summary>
	/// Runs a command and copies what it writes to the given streams as it arrives.
	/// </summary>
	/// <param name="command">The command to run.</param>
	/// <param name="standardOutput">The destination of the standard output.</param>
	/// <param name="standardError">The destination of the standard error.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}" /> that returns the exit code.</returns>
	/// <exception cref="Win32Exception">The executable could not be started.</exception>
	/// <exception cref="OperationCanceledException">The token was canceled. The child process and its children are killed.</exception>
	Task<int> RunAsync(CliCommand command, Stream standardOutput, Stream standardError, CancellationToken cancellationToken = default);
}
