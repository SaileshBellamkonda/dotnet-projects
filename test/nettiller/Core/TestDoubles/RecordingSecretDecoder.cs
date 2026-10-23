// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// An <see cref="ISecretDecoder"/> that answers as the test says (a fixed value, a table of references, nothing, or a failure) and records the references and the tokens it was asked with.
/// </summary>
/// <remarks>
/// The values a test gives are obviously fake placeholders; the decoder never reads an environment variable or a file.
/// </remarks>
internal sealed class RecordingSecretDecoder : ISecretDecoder
{
	private readonly Lock _gate = new();

	private readonly List<string> _references = [];

	private readonly List<CancellationToken> _tokens = [];

	private readonly Func<string, string?> _decode;

	/// <summary>Initializes a new instance of the <see cref="RecordingSecretDecoder"/> class.</summary>
	/// <param name="scheme">The scheme the decoder answers to.</param>
	/// <param name="decode">Computes the answer for a reference; it may throw.</param>
	public RecordingSecretDecoder(string scheme, Func<string, string?> decode)
	{
		ArgumentNullException.ThrowIfNull(decode);

		Scheme = scheme;
		_decode = decode;
	}

	/// <inheritdoc/>
	public string Scheme { get; }

	/// <summary>Gets or sets whether a failure of <c>decode</c> reaches the caller as the fault of the returned task instead of an exception from the call.</summary>
	public bool FaultsAsynchronously { get; set; }

	/// <summary>Gets the number of references the decoder was asked to decode.</summary>
	public int Calls
	{
		get
		{
			lock (_gate)
			{
				return _references.Count;
			}
		}
	}

	/// <summary>Gets a snapshot of the references the decoder was asked to decode, in order.</summary>
	public IReadOnlyList<string> References
	{
		get
		{
			lock (_gate)
			{
				return [.. _references];
			}
		}
	}

	/// <summary>Gets a snapshot of the tokens the decoder was called with, in order.</summary>
	public IReadOnlyList<CancellationToken> Tokens
	{
		get
		{
			lock (_gate)
			{
				return [.. _tokens];
			}
		}
	}

	/// <summary>Creates a decoder that answers every reference with one value.</summary>
	/// <param name="scheme">The scheme.</param>
	/// <param name="value">The value, or <see langword="null"/> for a decoder that knows no reference.</param>
	/// <returns>The decoder.</returns>
	public static RecordingSecretDecoder Fixed(string scheme, string? value) => new(scheme, _ => value);

	/// <summary>Creates a decoder that answers the references of a table and nothing else.</summary>
	/// <param name="scheme">The scheme.</param>
	/// <param name="table">The references and their values.</param>
	/// <returns>The decoder.</returns>
	public static RecordingSecretDecoder Table(string scheme, IReadOnlyDictionary<string, string> table)
	{
		ArgumentNullException.ThrowIfNull(table);

		return new RecordingSecretDecoder(scheme, reference => table.TryGetValue(reference, out string? value) ? value : null);
	}

	/// <summary>Creates a decoder whose every call fails with an exception.</summary>
	/// <param name="scheme">The scheme.</param>
	/// <param name="failure">The exception.</param>
	/// <returns>The decoder.</returns>
	public static RecordingSecretDecoder Failing(string scheme, Exception failure) => new(scheme, _ => throw failure);

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The double reports whatever the scripted answer throws as the fault of the task, as a real asynchronous decoder does.")]
	public ValueTask<string?> DecodeAsync(string reference, CancellationToken cancellationToken)
	{
		lock (_gate)
		{
			_references.Add(reference);
			_tokens.Add(cancellationToken);
		}

		if (!FaultsAsynchronously)
		{
			return ValueTask.FromResult(_decode(reference));
		}

		try
		{
			return ValueTask.FromResult(_decode(reference));
		}
		catch (Exception failure)
		{
			return ValueTask.FromException<string?>(failure);
		}
	}
}
