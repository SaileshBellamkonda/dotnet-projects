// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// What a scripted platform lets a test do with configuration mode.
/// </summary>
internal sealed record ConfigCase
{
	/// <summary>Gets the configuration lines the device accepts.</summary>
	public required IReadOnlyList<string> Lines { get; init; }

	/// <summary>Gets the options a successful push uses (<c>CommitAfter</c> on a commit-model platform).</summary>
	public required ConfigOptions Options { get; init; }

	/// <summary>Gets a line the device refuses.</summary>
	public required string RejectedLine { get; init; }

	/// <summary>Gets the error pattern that matches the refusal text of the device.</summary>
	public required string ErrorPattern { get; init; }

	/// <summary>Gets whether the platform activates a change only on commit.</summary>
	public bool CommitModel { get; init; }

	/// <summary>Gets whether <c>SaveAfter</c> is meaningful on the platform (a commit-model platform saves through the commit).</summary>
	public bool SupportsSave { get; init; }
}
