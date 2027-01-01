// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx;

/// <summary>
/// The name and version of the activity of the sample pack, for a client that starts an orchestration without referencing the implementation.
/// </summary>
/// <remarks>
/// <para>
/// The constants are the values of the <c>[Activity]</c> attribute of <see cref="ISampleActivities"/>; the name never carries the service key. A behavior change ships as a new version constant next to the old one, never by editing a
/// released version. When the activities are registered for a credential domain with a service key, the runtime name is prefixed with that key, for example <c>lab/Sample/Echo</c>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class SampleActivityConstants
{
	/// <summary>The name of the activity that sends the echo command to the device: the pack name, a slash and the operation.</summary>
	public const string ACT_ECHO_NAME = "Sample/Echo";

	/// <summary>The version of the echo activity.</summary>
	public const string ACT_ECHO_VERSION = "V1";
}
