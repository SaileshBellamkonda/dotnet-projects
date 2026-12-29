// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml;

namespace GoldBull.Workflow.Steps.Transform.Internal;

/// <summary>The source of a step, held in memory after its size has been checked.</summary>
internal sealed class TransformSource
{
	private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly string? _text;
	private readonly byte[] _bytes;

	private TransformSource(string? text, byte[] bytes, UnixFileMode? mode)
	{
		_text = text;
		_bytes = bytes;
		Mode = mode;
	}

	/// <summary>Gets the Unix permissions of the file that was read, or <see langword="null"/> for text and on Windows.</summary>
	public UnixFileMode? Mode { get; }

	/// <summary>Takes the text of a source, or reads its file.</summary>
	/// <param name="source">The source of the request.</param>
	/// <param name="path">The resolved path of the file, or <see langword="null"/> when the source is text.</param>
	/// <param name="maxBytes">The largest source in UTF-8 bytes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the reading.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the source.</returns>
	/// <exception cref="StepFailureException">The source is larger than <paramref name="maxBytes"/>.</exception>
	public static async Task<TransformSource> ReadAsync(FileContentV1 source, string? path, int maxBytes, CancellationToken cancellationToken)
	{
		if (path is null)
		{
			string text = source.Text!;
			return text.Length <= maxBytes && Encoding.UTF8.GetByteCount(text) <= maxBytes ? new(text, [], mode: null) : throw TooLarge(maxBytes);
		}

		FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81_920, useAsync: true);
		await using (file.ConfigureAwait(false))
		{
			if (file.Length > maxBytes)
			{
				throw TooLarge(maxBytes);
			}

			// The file can grow after the check above
			using CappedStream capped = new(file, maxBytes, leaveOpen: true);
			using MemoryStream content = new();
			try
			{
				await capped.CopyToAsync(content, cancellationToken).ConfigureAwait(false);
			}
			catch (IOException) when (capped.LimitExceeded)
			{
				throw TooLarge(maxBytes);
			}

			UnixFileMode? mode = OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(file.SafeFileHandle);
			return new(null, content.ToArray(), mode);
		}
	}

	/// <summary>Gets the source as text. A file must hold UTF-8, with or without a byte order mark.</summary>
	/// <returns>The text.</returns>
	/// <exception cref="StepFailureException">The file does not hold UTF-8.</exception>
	public string GetText()
	{
		if (_text is not null)
		{
			return _text;
		}

		ReadOnlySpan<byte> bytes = _bytes;
		if (bytes.StartsWith(Encoding.UTF8.Preamble))
		{
			bytes = bytes[Encoding.UTF8.Preamble.Length..];
		}

		try
		{
			return _strictUtf8.GetString(bytes);
		}
		catch (DecoderFallbackException)
		{
			throw Refusal.Because("The source file is not UTF-8 text.");
		}
	}

	/// <summary>Makes an XML reader. A file is read in the encoding that it declares.</summary>
	/// <param name="settings">The settings of the reader.</param>
	/// <returns>The reader, which the caller disposes.</returns>
	public XmlReader CreateXmlReader(XmlReaderSettings settings)
	{
		ArgumentNullException.ThrowIfNull(settings);

		settings.CloseInput = true;
		return _text is null
			? XmlReader.Create(new MemoryStream(_bytes, writable: false), settings)
			: XmlReader.Create(new StringReader(_text), settings);
	}

	private static StepFailureException TooLarge(int maxBytes) => Refusal.Because($"The source is larger than {maxBytes} bytes.");
}
