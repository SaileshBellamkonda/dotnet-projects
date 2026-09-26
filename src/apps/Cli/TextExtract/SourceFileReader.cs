// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads a file of the source directory whole, as bytes or as strictly decoded UTF-8 text.
/// </summary>
/// <remarks>
/// <para>
/// Nothing here goes through a text reader, so the characters of a file are exactly those of its bytes: no byte-order mark
/// is detected or removed and no line end is translated.
/// </para>
/// </remarks>
internal static class SourceFileReader
{
	/// <summary>
	/// The byte-order mark that the text of a file may start with; a caller that accepts one drops it.
	/// </summary>
	internal const char BYTE_ORDER_MARK = '\uFEFF';

	/// <summary>
	/// Reads the bytes of a file.
	/// </summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="displayName">The name shown in the message when the file cannot be read.</param>
	/// <param name="bytes">The content when the file was read; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when the file cannot be read; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the file was read.</returns>
	internal static bool TryReadBytes(
		string path,
		string displayName,
		[NotNullWhen(true)] out byte[]? bytes,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(displayName);

		try
		{
			bytes = File.ReadAllBytes(path);
			error = null;
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			bytes = null;
			error = "cannot read '" + displayName + "': " + ex.Message;
			return false;
		}
	}

	/// <summary>
	/// Reads a file as UTF-8 text.
	/// </summary>
	/// <param name="path">The path of the file.</param>
	/// <param name="displayName">The name shown in the message when the file cannot be read or decoded.</param>
	/// <param name="text">The text when the file was read and is valid UTF-8; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when it was not; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the file was read and is valid UTF-8.</returns>
	internal static bool TryReadText(
		string path,
		string displayName,
		[NotNullWhen(true)] out string? text,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(displayName);

		text = null;
		if (!TryReadBytes(path, displayName, out byte[]? bytes, out error))
		{
			return false;
		}

		if (!TextEncodings.TryDecode(bytes, out text))
		{
			error = "'" + displayName + "' is not valid UTF-8";
			return false;
		}

		error = null;
		return true;
	}
}
