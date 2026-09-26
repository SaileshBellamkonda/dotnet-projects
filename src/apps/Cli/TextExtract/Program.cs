// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The entry point of the TextExtract converter application, a console program that converts a collection of legacy
/// template files into a bundle of TextExtract templates and a catalog (<c>convert</c>), lints template files and catalogs
/// (<c>lint</c>), converts one legacy template file of the user (<c>import</c>), runs templates over an input (<c>run</c>),
/// prints the schema of a record (<c>schema</c>), runs fixtures against a bundle (<c>test</c>) and suggests a template from
/// samples (<c>suggest</c>).
/// </summary>
/// <seealso cref="ConverterApplication"/>
internal static class Program
{
	/// <summary>
	/// The entry point: runs the converter on the real standard streams and turns Ctrl+C into a cancellation.
	/// </summary>
	/// <param name="args">The arguments of the process: the name of a command and the arguments of the command.</param>
	/// <returns>The exit code of the process; see <see cref="ExitCodes"/>.</returns>
	private static int Main(string[] args)
	{
		using CancellationTokenSource cancellation = new();

		ConsoleCancelEventHandler onCancel = (_, e) =>
		{
			e.Cancel = true;
			cancellation.Cancel();
		};

		Console.CancelKeyPress += onCancel;
		try
		{
			using Stream standardOutput = Console.OpenStandardOutput();
			using Stream standardError = Console.OpenStandardError();
			return ConverterApplication.Run(args, standardOutput, standardError, cancellation.Token);
		}
		finally
		{
			Console.CancelKeyPress -= onCancel;
		}
	}
}
