// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.Utils.Processes;

/// <summary>One program to run with <see cref="ProcessRunner"/>.</summary>
/// <remarks>
/// The type is a class and no record, so that a request written to a log does not print its input or environment, which may
/// hold secrets.
/// </remarks>
public sealed class ProcessRunRequest
{
	/// <summary>Gets the fully qualified path of the program.</summary>
	/// <value>The path. A batch file (<c>.bat</c>, <c>.cmd</c>) is refused.</value>
	public required string FileName { get; init; }

	/// <summary>Gets the arguments, each passed to the program as it is.</summary>
	/// <value>The arguments. Empty by default.</value>
	public IReadOnlyList<string> Arguments { get; init; } = [];

	/// <summary>Gets the working directory of the program.</summary>
	/// <value>A fully qualified path, or <see langword="null"/> for the directory of the current process.</value>
	public string? WorkingDirectory { get; init; }

	/// <summary>Gets the whole environment of the program: it inherits no variable.</summary>
	/// <value>The variables. Empty by default. Windows programs usually need <c>SystemRoot</c>.</value>
	public IReadOnlyDictionary<string, string> Environment { get; init; } = ReadOnlyDictionary<string, string>.Empty;

	/// <summary>Gets the text written to the standard input as UTF-8.</summary>
	/// <value>The text, or <see langword="null"/> for none. The input is closed either way.</value>
	public string? StandardInput { get; init; }

	/// <summary>Gets how long the program may run.</summary>
	/// <value>A positive time, or <see cref="Timeout.InfiniteTimeSpan"/> when only the cancellation token ends it.</value>
	public required TimeSpan Timeout { get; init; }

	/// <summary>Gets how long a program that has to end is given to stop by itself before it is killed.</summary>
	/// <value>
	/// Zero, the default, kills at once. A positive time first asks the program to stop: <c>SIGINT</c> to the program on Unix,
	/// Ctrl+Break to its process group on Windows.
	/// </value>
	/// <remarks>
	/// Where the request cannot be sent, as on Windows without a console, the program is killed at once. The time comes on
	/// top of <see cref="Timeout"/>.
	/// </remarks>
	public TimeSpan StopGracePeriod { get; init; }

	/// <summary>Gets the largest number of characters kept of the standard output and of the standard error.</summary>
	/// <value>The number for each of the two. Defaults to 65,536.</value>
	public int MaxOutputLength { get; init; } = 65_536;

	/// <summary>Gets the stream that receives the standard output as bytes instead of the result.</summary>
	/// <value>The stream, which stays open, or <see langword="null"/> to keep the output as text.</value>
	public Stream? StandardOutputTarget { get; init; }

	/// <summary>Gets the largest number of bytes written to <see cref="StandardOutputTarget"/>.</summary>
	/// <value>The number. Defaults to 16 MiB.</value>
	public long MaxStandardOutputBytes { get; init; } = 16_777_216;
}
