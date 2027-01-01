// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions;

/// <summary>
/// The answer of an <see cref="ILodeImportResolver"/>.
/// </summary>
public sealed class LodeImportResult
{
	private LodeImportResult(LodeImportStatus status, ReadOnlyMemory<byte> content, string? source)
	{
		Status = status;
		Content = content;
		Source = source;
	}

	/// <summary>Gets the answer for a reference that is allowed and has no document.</summary>
	/// <value>The answer.</value>
	public static LodeImportResult NotFound { get; } = new(LodeImportStatus.NotFound, default, null);

	/// <summary>Gets the answer for a reference outside the allow-list.</summary>
	/// <value>The answer.</value>
	public static LodeImportResult Blocked { get; } = new(LodeImportStatus.Blocked, default, null);

	/// <summary>Gets what the resolver did.</summary>
	/// <value>The status.</value>
	public LodeImportStatus Status { get; }

	/// <summary>Gets the bytes of the document.</summary>
	/// <value>Empty unless the document was loaded.</value>
	public ReadOnlyMemory<byte> Content { get; }

	/// <summary>Gets the full name of the document, against which its own references are read.</summary>
	/// <value><see langword="null"/> unless the document was loaded.</value>
	public string? Source { get; }

	/// <summary>Makes the answer for a document that was loaded.</summary>
	/// <param name="content">The bytes of the document.</param>
	/// <param name="source">The full name of the document.</param>
	/// <returns>The answer.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="source"/> is <see langword="null"/> or empty.</exception>
	public static LodeImportResult Loaded(ReadOnlyMemory<byte> content, string source)
	{
		ArgumentException.ThrowIfNullOrEmpty(source);
		return new(LodeImportStatus.Loaded, content, source);
	}
}
