// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace GoldBull.Ui.Shell;

/// <summary>
/// A page of a module, which the router of the shell finds in this assembly.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "A router only finds exported components.")]
[Route("/sample-module-page")]
public sealed class SampleModulePage : ComponentBase
{
	/// <inheritdoc/>
	protected override void BuildRenderTree(RenderTreeBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		builder.AddMarkupContent(0, "<h1>Sample module page</h1>");
	}
}
