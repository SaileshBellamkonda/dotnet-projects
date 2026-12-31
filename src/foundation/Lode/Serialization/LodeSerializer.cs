// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Writing;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// Reads documents into the types of a context and writes their values.
/// </summary>
public static class LodeSerializer
{
	/// <summary>Reads a document into a type.</summary>
	/// <typeparam name="T">The type.</typeparam>
	/// <param name="utf8">The bytes of the document.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <param name="sourceName">The name of the document, which diagnostics carry.</param>
	/// <returns>The value and the diagnostics.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the context holds no metadata for the type.</exception>
	public static LodeDeserializeResult<T> Deserialize<T>(ReadOnlySpan<byte> utf8, LodeSerializerContext context, string? sourceName = null)
	{
		LodeTypeInfo<T> info = Require<T>(context);
		LodeSerializerOptions options = context.Options;
		LodeLimits limits = options.Limits ?? new LodeLimits();
		SourcePositions positions = new();

		// Unknown tags are judged below: the reader does not know the registries.
		LodeReaderOptions readerOptions = new() { Limits = limits, Lenient = options.Lenient, SourceName = sourceName };
		Utf8LodeReader reader = new(utf8, readerOptions) { Positions = positions };
		LodeReadResult read = reader.ReadDocument();
		if (read.Document is null)
		{
			return new LodeDeserializeResult<T>(false, default, read.Diagnostics);
		}

		(bool succeeded, object? value, IReadOnlyList<LodeDiagnostic> diagnostics) = Bind(info, read.Document, positions, utf8, context, limits, options.RejectUnknownTags, sourceName, read.Diagnostics);
		return new LodeDeserializeResult<T>(succeeded, succeeded ? (T?)value : default, diagnostics);
	}

	// Binds a document that has been read; a document without recorded positions gives diagnostics without them.
	internal static (bool Succeeded, object? Value, IReadOnlyList<LodeDiagnostic> Diagnostics) Bind(
		LodeTypeInfo info,
		LodeNode document,
		SourcePositions positions,
		ReadOnlySpan<byte> utf8,
		LodeSerializerContext context,
		LodeLimits limits,
		bool rejectUnknownTags,
		string? sourceName,
		IReadOnlyList<LodeDiagnostic> warnings)
	{
		LodeBinder binder = new(positions, limits, context.Options.RegexMatchTimeout);
		if (rejectUnknownTags)
		{
			RejectUnknownTags(document, context, binder);
		}

		bool succeeded = binder.Bind(info, document, false, out object? value);
		if (succeeded && binder.Errors.Count == 0)
		{
			return (true, value, warnings);
		}

		DiagnosticBag diagnostics = new(limits.MaxDiagnostics, sourceName);
		foreach (LodeDiagnostic warning in warnings)
		{
			diagnostics.Add(warning);
		}

		foreach ((string code, TextPosition? at, string path, string[] values) in binder.Errors)
		{
			string excerpt = at is { } position ? Lexer.Excerpt(utf8, position.Offset) : string.Empty;
			LodeDiagnostic diagnostic = DiagnosticFactory.Create(code, at?.Line ?? 0, at?.Column ?? 0, at?.Offset ?? -1, excerpt, sourceName, values);
			diagnostics.Add(diagnostic with { Path = path.Length == 0 ? null : path });
		}

		return (false, null, diagnostics.ToList());
	}

	/// <summary>Writes a value as Lode data.</summary>
	/// <typeparam name="T">The declared type of the value.</typeparam>
	/// <param name="value">The value.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <returns>The data.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the context holds no metadata for the type, a registry does not hold a runtime type, a member that is
	/// not nullable is null, the value nests too deeply or holds too many values, an enum value has no declared name, a
	/// flags value has a bit that no member covers, or an address has a zone identifier.
	/// </exception>
	public static LodeNode SerializeToNode<T>(T value, LodeSerializerContext context)
	{
		return SerializeToNode(Require<T>(context), value, context);
	}

	internal static LodeNode SerializeToNode(LodeTypeInfo info, object? value, LodeSerializerContext context)
	{
		if (value is null && !info.AcceptsNull)
		{
			throw new InvalidOperationException("The value is null and its type is not nullable.");
		}

		LodeLimits limits = context.Options.Limits ?? new LodeLimits();
		return new LodeNodeWriter(context.Options.WriterMode, limits).Write(info, value, 1);
	}

	/// <summary>Writes a value as the pretty text.</summary>
	/// <typeparam name="T">The declared type of the value.</typeparam>
	/// <param name="value">The value.</param>
	/// <param name="context">The context that holds the metadata of the type.</param>
	/// <returns>The UTF-8 text.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Thrown when <see cref="SerializeToNode{T}"/> throws (so also for an enum value without a declared name or a flags bit
	/// that no member covers), the text breaches a limit of a document, or a string or key has no text (<c>GBLD0310</c>).
	/// </exception>
	public static byte[] Serialize<T>(T value, LodeSerializerContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		LodeNode node = SerializeToNode(value, context);
		ArrayBufferWriter<byte> output = new();
		return new LodeWriter(output, context.Options.Limits).TryWrite(node, out LodeDiagnostic? diagnostic)
			? output.WrittenSpan.ToArray()
			: throw new InvalidOperationException($"{diagnostic?.Code}: {diagnostic?.Message}");
	}

	private static LodeTypeInfo<T> Require<T>(LodeSerializerContext context)
	{
		ArgumentNullException.ThrowIfNull(context);
		return context.GetTypeInfo<T>() ?? throw new InvalidOperationException($"The context holds no metadata for '{LodeTypeInfo.Display(typeof(T))}'.");
	}

	// The values are walked with a list, not on the call stack.
	private static void RejectUnknownTags(LodeNode document, LodeSerializerContext context, LodeBinder binder)
	{
		Stack<LodeNode> pending = new();
		pending.Push(document);
		while (pending.TryPop(out LodeNode? node) && !binder.Full)
		{
			switch (node)
			{
				case LodeMap map:
					for (int entry = map.Entries.Count - 1; entry >= 0; entry--)
					{
						pending.Push(map.Entries[entry].Value);
					}

					break;
				case LodeList list:
					for (int item = list.Items.Count - 1; item >= 0; item--)
					{
						pending.Push(list.Items[item]);
					}

					break;
				case LodeTagged tagged:
					if (!context.IsRegisteredTag(tagged.Name))
					{
						binder.Unknown.Add(tagged);
						binder.Fail(DiagnosticCodes.GBLD0305, tagged, tagged.Name);
					}

					if (tagged.Payload is not null)
					{
						pending.Push(tagged.Payload);
					}

					break;
			}
		}
	}
}
