// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Http;

/// <summary>The options of the <c>Http/Send</c> step, named by the service key of <c>AddHttpSteps</c>.</summary>
public sealed class HttpStepOptions
{
	/// <summary>Gets the folders a file part may be read from.</summary>
	/// <value>Absolute paths. With none, every local path is refused.</value>
	public IList<string> AllowedRoots { get; } = [];

	/// <summary>Gets or sets the largest body of an answer that a step keeps.</summary>
	/// <value>Bytes, 262,144 by default. A larger answer fails the step.</value>
	public int MaxInlineBytes { get; set; } = 262_144;
}
