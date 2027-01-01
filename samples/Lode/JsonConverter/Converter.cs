// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Lode.Sample.JsonConverter;

/// <summary>
/// The three conversions. Each one prints its result, or the diagnostics of an input that cannot be converted.
/// </summary>
internal static class Converter
{
	/// <summary>Converts a JSON file to Lode in the pretty form. No type is guessed from a string.</summary>
	/// <param name="path">The JSON file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code.</returns>
	public static async Task<int> ToLodeAsync(string path, CancellationToken cancellationToken = default)
	{
		byte[] json = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
		LodeReadResult result = JsonToLode.Read(json, sourceName: Path.GetFileName(path));
		return result.Document is { } document ? Write(document, compact: false, sorted: false) : Fail(result.Diagnostics);
	}

	/// <summary>Converts a Lode data file to JSON. A user tag has no JSON form and is an error.</summary>
	/// <param name="path">The Lode file.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code.</returns>
	public static async Task<int> ToJsonAsync(string path, CancellationToken cancellationToken = default)
	{
		byte[] lode = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
		ArrayBufferWriter<byte> output = new();
		IReadOnlyList<LodeDiagnostic> diagnostics = LodeToJson.Convert(lode, output, new LodeReaderOptions { SourceName = Path.GetFileName(path) });
		if (diagnostics.Count > 0)
		{
			return Fail(diagnostics);
		}

		Console.WriteLine(Encoding.UTF8.GetString(output.WrittenSpan));
		return 0;
	}

	/// <summary>Writes a Lode data file in a canonical form. Comments are not data and are dropped.</summary>
	/// <param name="path">The Lode file.</param>
	/// <param name="compact">Whether to write one line instead of the pretty form.</param>
	/// <param name="sorted">Whether to order the keys of every map.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code.</returns>
	public static async Task<int> FormatAsync(string path, bool compact, bool sorted, CancellationToken cancellationToken = default)
	{
		byte[] lode = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
		LodeReadResult result = new Utf8LodeReader(lode, new LodeReaderOptions { SourceName = Path.GetFileName(path) }).ReadDocument();
		return result.Document is { } document ? Write(document, compact, sorted) : Fail(result.Diagnostics);
	}

	private static int Write(LodeNode document, bool compact, bool sorted)
	{
		ArrayBufferWriter<byte> output = new();
		bool written = compact
			? new CompactWriter(output, sorted: sorted).TryWrite(document, out LodeDiagnostic? diagnostic)
			: new LodeWriter(output, sorted: sorted).TryWrite(document, out diagnostic);
		if (!written)
		{
			return Fail(diagnostic is { } error ? [error] : []);
		}

		// The pretty form ends with a line ending, the compact form does not.
		Console.Write(Encoding.UTF8.GetString(output.WrittenSpan));
		if (compact)
		{
			Console.WriteLine();
		}

		return 0;
	}

	private static int Fail(IReadOnlyList<LodeDiagnostic> diagnostics)
	{
		foreach (LodeDiagnostic diagnostic in diagnostics)
		{
			Console.Error.WriteLine(string.Create(
				CultureInfo.InvariantCulture,
				$"{diagnostic.Source}:{diagnostic.Line}:{diagnostic.Column} {diagnostic.Code} {diagnostic.Message}"));
		}

		return 1;
	}
}
