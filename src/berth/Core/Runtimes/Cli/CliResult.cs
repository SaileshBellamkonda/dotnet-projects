#nullable enable

using System;
using System.Text;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Holds what a finished command returned.
/// </summary>
/// <param name="ExitCode">The exit code.</param>
/// <param name="Output">The bytes of the standard output.</param>
/// <param name="Error">The bytes of the standard error.</param>
internal readonly record struct CliResult(int ExitCode, ReadOnlyMemory<byte> Output, ReadOnlyMemory<byte> Error)
{
	/// <summary>
	/// Gets the standard output as text.
	/// </summary>
	/// <value>The output decoded as UTF-8. Binary output is read from <see cref="Output" /> instead.</value>
	public string OutputText => Encoding.UTF8.GetString(Output.Span);

	/// <summary>
	/// Gets the standard error as text.
	/// </summary>
	/// <value>The error output decoded as UTF-8.</value>
	public string ErrorText => Encoding.UTF8.GetString(Error.Span);
}
