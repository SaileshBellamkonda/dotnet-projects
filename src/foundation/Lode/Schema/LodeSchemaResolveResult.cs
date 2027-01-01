// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// The answer of a schema resolver.
/// </summary>
public sealed class LodeSchemaResolveResult
{
	private LodeSchemaResolveResult(LodeSchemaResolveStatus status, ReadOnlyMemory<byte> content, string? source)
	{
		Status = status;
		Content = content;
		Source = source;
	}

	/// <summary>Gets the answer that there is nothing to load.</summary>
	/// <value>The shared instance.</value>
	public static LodeSchemaResolveResult NotFound { get; } = new(LodeSchemaResolveStatus.NotFound, default, null);

	/// <summary>Gets the answer that the policy refuses the reference.</summary>
	/// <value>The shared instance.</value>
	public static LodeSchemaResolveResult Blocked { get; } = new(LodeSchemaResolveStatus.Blocked, default, null);

	/// <summary>Gets the answer that the schema is larger than the limit.</summary>
	/// <value>The shared instance.</value>
	public static LodeSchemaResolveResult TooLarge { get; } = new(LodeSchemaResolveStatus.TooLarge, default, null);

	/// <summary>Gets what was found.</summary>
	/// <value>The status.</value>
	public LodeSchemaResolveStatus Status { get; }

	/// <summary>Gets the bytes of the schema as they were received.</summary>
	/// <value>Empty unless the schema was loaded.</value>
	public ReadOnlyMemory<byte> Content { get; }

	/// <summary>Gets where the schema was loaded from, which relative imports of it are read against.</summary>
	/// <value><see langword="null"/> unless the schema was loaded.</value>
	public string? Source { get; }

	/// <summary>Makes the answer that carries a schema.</summary>
	/// <param name="content">The bytes of the schema.</param>
	/// <param name="source">Its full path or address.</param>
	/// <returns>The answer.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
	public static LodeSchemaResolveResult Loaded(ReadOnlyMemory<byte> content, string source)
	{
		ArgumentNullException.ThrowIfNull(source);
		return new(LodeSchemaResolveStatus.Loaded, content, source);
	}
}
