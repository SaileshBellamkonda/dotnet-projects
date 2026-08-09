// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.Ui.Shell.Theme;

/// <summary>
/// The colour mode a user can choose.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="System"/> sets no explicit <c>dark</c> class on the page: the browser follows the operating system.
/// </para>
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<ShellColorMode>))]
public enum ShellColorMode
{
	/// <summary>Follows the operating system.</summary>
	[JsonStringEnumMemberName("system")]
	System = 0,

	/// <summary>Always light.</summary>
	[JsonStringEnumMemberName("light")]
	Light = 1,

	/// <summary>Always dark.</summary>
	[JsonStringEnumMemberName("dark")]
	Dark = 2,
}
