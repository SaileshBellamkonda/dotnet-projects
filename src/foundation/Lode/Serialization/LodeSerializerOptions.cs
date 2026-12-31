// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Serialization;

/// <summary>
/// The options of typed reading and writing.
/// </summary>
public sealed class LodeSerializerOptions
{
	/// <summary>Gets how the tags of polymorphic slots are written.</summary>
	/// <value>The default is <see cref="WriterMode.Stable"/>.</value>
	public WriterMode WriterMode { get; init; }

	/// <summary>Gets the limits of reading and writing.</summary>
	/// <value><see langword="null"/>, the default, for the default limits.</value>
	public LodeLimits? Limits { get; init; }

	/// <summary>Gets the match timeout of a <see cref="System.Text.RegularExpressions.Regex"/> that a document gives.</summary>
	/// <value>The default is one second; it cannot be infinite.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value set is zero, negative or longer than a match may run.</exception>
	public TimeSpan RegexMatchTimeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(value.TotalMilliseconds, int.MaxValue);
			field = value;
		}
	} = TimeSpan.FromSeconds(1);

	/// <summary>Gets a value indicating whether a tag that no registry holds is <see cref="DiagnosticCodes.GBLD0305"/>.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool RejectUnknownTags { get; init; }

	/// <summary>Gets a value indicating whether a newer minor version of a document is accepted.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool Lenient { get; init; }
}
