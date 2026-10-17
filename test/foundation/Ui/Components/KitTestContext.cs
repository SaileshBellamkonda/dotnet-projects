// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Components;

/// <summary>
/// A bUnit context with what the component kit needs from a host, and a clock the test moves by hand.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class of public xUnit test classes.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants follow the UPPER_SNAKE_CASE convention.")]
public abstract class KitTestContext : BunitContext
{
	/// <summary>The path under which the components import the script of the kit.</summary>
	protected const string SCRIPT_PATH = "./_content/GoldBull.Ui/ui.js";

	/// <summary>The browser function the components copy through.</summary>
	protected const string CLIPBOARD_WRITE = "navigator.clipboard.writeText";

	/// <summary>Registers the Lumeo services and the clock; bUnit runs no script.</summary>
	/// <remarks>
	/// Nothing is rendered here, so that a test can still register services of its own. A test that opens a dialog or
	/// shows a toast calls <see cref="LumeoTestExtensions.AddLumeoForTests"/>, which renders the providers.
	/// </remarks>
	protected KitTestContext()
	{
		Services.AddLumeo();
		Services.AddSingleton<TimeProvider>(Clock);
		JSInterop.Mode = JSRuntimeMode.Loose;
	}

	/// <summary>Gets the clock of the components.</summary>
	private protected ManualClock Clock { get; } = new(new DateTimeOffset(2026, 1, 2, 10, 0, 0, TimeSpan.Zero));
}
