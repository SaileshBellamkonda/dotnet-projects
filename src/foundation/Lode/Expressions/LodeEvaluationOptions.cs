// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions;

/// <summary>
/// The options of <see cref="LodeEvaluator"/>.
/// </summary>
public sealed class LodeEvaluationOptions
{
	/// <summary>Gets a value indicating whether a newer minor version is accepted.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool Lenient { get; init; }

	/// <summary>Gets a value indicating whether a tag that is no standard tag is an error.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	public bool RejectUnknownTags { get; init; }

	/// <summary>Gets the limits of the operation.</summary>
	/// <value><see langword="null"/>, the default, for the default limits.</value>
	public LodeLimits? Limits { get; init; }

	/// <summary>Gets the name of the document, which diagnostics carry.</summary>
	/// <value>The default is <see langword="null"/>.</value>
	public string? SourceName { get; init; }

	/// <summary>Gets the functions of the program that documents may call.</summary>
	/// <value>The default is <see langword="null"/>: there is none.</value>
	public LodeHostFunctions? HostFunctions { get; init; }

	/// <summary>Gets what loads the documents that <c>import</c> entries name.</summary>
	/// <value>The default is <see langword="null"/>: no import can be loaded.</value>
	public ILodeImportResolver? ImportResolver { get; init; }

	/// <summary>Gets a value indicating whether a <c>%schema</c> directive is reported as ignored, <c>GBLD0515</c>.</summary>
	/// <value>The default is <see langword="false"/>.</value>
	internal bool IgnoresSchema { get; init; }
}
