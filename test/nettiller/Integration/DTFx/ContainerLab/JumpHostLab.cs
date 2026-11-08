// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The shared lab of <see cref="JumpHostContainerLabTests"/>: a bastion and an unpublished device joined by four data links (see <see cref="BastionLab"/>), one per test.
/// </summary>
/// <remarks>The link each test owns is named by the constants below; a test cuts or restores only its own link.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces its type to be public.")]
public sealed class JumpHostLab : BastionLab
{
	/// <summary>The link the run-commands test owns; it stays up.</summary>
	internal const int RUN_LINK = 0;

	/// <summary>The link the cut-link test owns; the test cuts it before it connects.</summary>
	internal const int CUT_LINK = 1;

	/// <summary>The link the wait-until-reachable test owns; it starts cut and the test restores it.</summary>
	internal const int WAIT_LINK = 2;

	/// <summary>The link the wrong-pin test owns; it stays up.</summary>
	internal const int WRONG_PIN_LINK = 3;

	/// <summary>Initializes a new instance of the <see cref="JumpHostLab"/> class.</summary>
	public JumpHostLab()
		: base("clab-nt-jumphost", 4)
	{
	}
}
