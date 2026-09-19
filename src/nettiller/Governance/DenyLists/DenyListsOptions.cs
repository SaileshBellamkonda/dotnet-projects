// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// The limits for the lists of dangerous commands: how long one command of a list may be and how many commands one list may hold.
/// </summary>
/// <remarks>
/// <para>
/// The options belong to the whole container, not to a credential domain, because the drivers belong to the whole container: they are the options without a name. The verbs of this package
/// (<see cref="DenyListsBuilderExtensions.AddDangerousCommandLists(IDriversBuilder)"/>) bind them from the configuration section <c>NetTiller:Governance:DenyLists</c> and validate them when the host starts, so an invalid value fails the start of the
/// application with a message that names the option and its limits and never the value. The container must provide <c>IConfiguration</c> (every ASP.NET Core and Generic Host application does).
/// </para>
/// <para>
/// The limits are the ones every list that is attached to a platform of the driver registry is held to when the host starts, whoever attached it: a list with a longer command or more commands fails the start with a message that names the platform, the option
/// and its limit and never a command (<see cref="DangerousCommandList"/>). They keep a list small enough to be reviewed by a person. A list is also bound by limits of its own, 1024 commands of 1024 characters, which the verb that attaches it enforces and which
/// the options cannot raise; the options only lower them.
/// </para>
/// </remarks>
public sealed class DenyListsOptions
{
	/// <summary>The largest value either limit can take.</summary>
	internal const int LIMIT = 1024;

	/// <summary>Gets or sets the longest command a list may hold, in characters.</summary>
	/// <value>From 1 to 1024. The default is 128.</value>
	public int MaxPatternLength { get; set; } = 128;

	/// <summary>Gets or sets the most commands one list may hold.</summary>
	/// <value>From 1 to 1024. The default is 64.</value>
	public int MaxPatternsPerList { get; set; } = 64;
}
