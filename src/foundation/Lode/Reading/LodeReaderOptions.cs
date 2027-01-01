// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Reading;

/// <summary>
/// The options of <see cref="Utf8LodeReader"/>.
/// </summary>
public sealed class LodeReaderOptions
{
	/// <summary>Gets the profile the program reads with.</summary>
	/// <value>The default is <see cref="LodeProfile.Data"/>. A directive in a document never widens it.</value>
	public LodeProfile Profile { get; init; }

	/// <summary>Gets a value indicating whether a newer minor version is accepted.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool Lenient { get; init; }

	/// <summary>Gets a value indicating whether a tag that is no standard tag is an error.</summary>
	/// <value>The default is <see langword="false"/>, which keeps such a tag as a <see cref="LodeTagged"/>.</value>
	public bool RejectUnknownTags { get; init; }

	/// <summary>Gets the limits of the read.</summary>
	/// <value><see langword="null"/>, the default, for the default limits.</value>
	public LodeLimits? Limits { get; init; }

	/// <summary>Gets the name of the document, which diagnostics carry.</summary>
	/// <value>The default is <see langword="null"/>.</value>
	public string? SourceName { get; init; }

	/// <summary>Gets a value indicating whether a <c>%schema</c> directive is reported as ignored, <c>GBLD0515</c>.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	internal bool IgnoresSchema { get; init; }
}
