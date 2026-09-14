// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <content>The texts of the exceptions thrown for a combination of commit options that the commit line cannot carry.</content>
internal sealed partial class JuniperJunosDriver
{
	private const string DELAY_WITHOUT_CONFIRM_MESSAGE = "A confirm delay belongs to a confirmed commit, so the commit must be confirmed.";

	private const string DELAY_NOT_POSITIVE_MESSAGE = "The confirm delay of a confirmed commit must be a positive number of minutes.";

	private const string CHECK_COMBINATION_MESSAGE = "A commit check only validates the candidate, so it cannot be combined with a confirmed commit or a comment.";
}
