// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Bunit.TestDoubles;

namespace GoldBull.Ui.Shell;

/// <summary>
/// A bUnit context set up as a host of the shell: the shell's services, a test authentication state and the scripts of
/// the shell and the component kit, which bUnit does not run.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Base class of public xUnit test classes.")]
public abstract class ShellTestContext : BunitContext
{
	/// <summary>Registers the shell and replaces its scripts.</summary>
	protected ShellTestContext()
	{
		JSInterop.Mode = JSRuntimeMode.Loose;
		Script = JSInterop.SetupModule("./_content/GoldBull.Ui.Shell/shell.js");
		Script.Mode = JSRuntimeMode.Loose;
		JSInterop.SetupModule("./_content/GoldBull.Ui/ui.js").Mode = JSRuntimeMode.Loose;
		Services.AddUiShell();
		Authorization = AddAuthorization();
	}

	/// <summary>Gets the script of the shell.</summary>
	private protected BunitJSModuleInterop Script { get; }

	/// <summary>Gets the signed-in user of the test; anonymous until set.</summary>
	private protected BunitAuthorizationContext Authorization { get; }
}
