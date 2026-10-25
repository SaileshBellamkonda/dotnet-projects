// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Drivers;
using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Planning;

/// <summary>
/// Serves the port-state profile of a built-in platform the way an orchestration receives it: from the default driver registry through the reader of the profiles project, through the mapper of the port profile
/// activity, through the converter that writes the activity result into the history, and into the compiled profile of the planners.
/// </summary>
/// <remarks>
/// The planner tests resolve their profiles here, so the data they judge is the data of the built-in table of the profiles package after every conversion a real run applies to it.
/// </remarks>
internal static class BuiltInPortProfiles
{
	private static readonly TypelessJsonDataConverter _converter = new();

	/// <summary>
	/// Gets the profile data the port profile activity returns for a device type, after the round trip through the history.
	/// </summary>
	/// <param name="deviceType">The device type, for example <c>cisco_ios</c>.</param>
	/// <returns>The data, or <see langword="null"/> when the platform of the device type has no profile.</returns>
	public static PortProfileV2? Dto(string? deviceType)
	{
		ResolvedPortStateProfile? state = AllDrivers.Registry.GetPortStateProfile(deviceType);
		if (state is null)
		{
			return null;
		}

		string recorded = _converter.Serialize(PortProfileMapper.ToDto(state));
		return _converter.Deserialize<PortProfileV2>(recorded);
	}

	/// <summary>
	/// Gets the text a profile is recorded as, which is what two profiles of one platform have in common (the compiled form holds delegates and is never equal to another instance).
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>The serialized data, or <see langword="null"/> when the platform has no profile.</returns>
	public static string? Text(string? deviceType) => Dto(deviceType) is { } dto ? _converter.Serialize(dto) : null;

	/// <summary>
	/// Compiles the profile of a device type, like the port-down orchestration does with the result of the activity.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>The compiled profile, or <see langword="null"/> when the platform has no profile.</returns>
	public static PortPlatformProfile? Resolve(string? deviceType)
		=> Dto(deviceType) is { } dto && PortPlatformProfile.TryCreate(dto, out PortPlatformProfile? profile, out _) ? profile : null;
}
