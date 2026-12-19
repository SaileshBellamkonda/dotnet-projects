// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Masks the literal secrets in text that arrives in pieces.
/// </summary>
/// <remarks>
/// <para>
/// Only the literal secrets are masked. The rules for device configuration work on whole lines (see <see cref="SecretMasker.MaskConfig"/>) and are not applied here, so a piece that ends without a line break is never delayed by them.
/// </para>
/// <para>
/// A stream is not thread-safe: the caller serializes the calls, as the session does for the pieces of one transcript. Open one stream for each conversation; streams of one <see cref="SecretMasker"/> do not share any state.
/// </para>
/// </remarks>
/// <seealso cref="SecretMasker"/>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The name says what it is: a stream of text pieces. It is not a System.IO.Stream and does not derive from one.")]
public sealed class SecretMaskStream
{
	private readonly SecretSet _secrets;

	private string _held = string.Empty;

	/// <summary>Initializes a new instance of the <see cref="SecretMaskStream"/> class.</summary>
	/// <param name="secrets">The secrets to mask.</param>
	internal SecretMaskStream(SecretSet secrets)
	{
		_secrets = secrets;
	}

	/// <summary>Gets whether the end of an earlier piece is held back.</summary>
	/// <value><see langword="true"/> when <see cref="Complete"/> would release text.</value>
	public bool HasHeldText => _held.Length > 0;

	/// <summary>Adds a piece of text and releases, masked, everything that can no longer be part of a secret.</summary>
	/// <param name="text">The next piece; an empty piece releases nothing new.</param>
	/// <returns>The held text of earlier pieces and <paramref name="text"/>, masked, up to the text that is held back now; <see cref="string.Empty"/> when all of it is held.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// What is held starts at the earliest position from which the rest of the text is the beginning of a secret, a complete secret included, because the next piece can continue it or the word around it. A secret of three
	/// to seven characters that starts with a letter, digit or underscore begins only at a word boundary. An occurrence to be masked that spans that position is held from its own start.
	/// </para>
	/// <para>
	/// The start of a piece and of the held text counts as a word boundary, so a short secret there can be masked although the text released before ends in a word character. Occurrences that only touch and are released
	/// by different calls each get their own mask.
	/// </para>
	/// </remarks>
	public string Push(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return _secrets.ScrubHoldingTail(_held + text, out _held);
	}

	/// <summary>Ends the text: replaces what is held back with the mask.</summary>
	/// <returns>The mask of the masker (<see cref="SecretMasker.MASK"/>, or <c>***</c> for one of <see cref="SecretMasker.ForCredentialDomain"/>) when text was held back, whatever it was; otherwise <see cref="string.Empty"/>.</returns>
	/// <remarks>The held text can be the beginning of a secret, so none of it is released. The stream holds nothing afterwards and can be used for another text.</remarks>
	public string Complete()
	{
		string rest = HasHeldText ? _secrets.MaskText : string.Empty;
		_held = string.Empty;
		return rest;
	}
}
