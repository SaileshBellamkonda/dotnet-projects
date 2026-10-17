// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// A root component that renders nothing: these tests exercise the endpoints beside the pages.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "A root component of the mapped test host.")]
public sealed class TestDocument : Microsoft.AspNetCore.Components.IComponent
{
	/// <inheritdoc/>
	public void Attach(RenderHandle renderHandle)
	{
		// Nothing is ever rendered.
	}

	/// <inheritdoc/>
	public Task SetParametersAsync(ParameterView parameters) => Task.CompletedTask;
}
