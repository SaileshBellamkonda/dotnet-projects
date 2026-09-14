// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <content>The texts of the exceptions thrown for commit options that the commit line cannot carry.</content>
internal sealed partial class PaloAltoPanosDriver
{
	private const string PARTIAL_OPTION_WITHOUT_PARTIAL_MESSAGE = "The commit sets options that exist only for a partial commit. Set the partial flag, or clear those options.";

	private const string VSYS_NAME_MESSAGE = "The virtual system name may hold only ASCII letters, digits, dots, underscores, and hyphens.";
}
