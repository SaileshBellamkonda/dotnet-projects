// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Builds the <see cref="PolicyContext"/> that a test hands to an <see cref="ICommandPolicy"/> when it calls the policy directly, without a client.
/// </summary>
internal static class PolicyContexts
{
	/// <summary>Creates the context of a call of the given kind to the default scripted Linux device.</summary>
	/// <param name="kind">The client member that was called.</param>
	/// <returns>The context.</returns>
	public static PolicyContext For(DeviceOperationKind kind) => new()
	{
		Kind = kind,
		Host = ClientRig.HOST,
		Port = 22,
		DeviceType = "linux",
		Identity = $"{ClientRig.HOST}:22",
	};

	/// <summary>Creates the operation context of a call of the given kind to the default scripted Linux device, which a test hands to the check that the client makes.</summary>
	/// <param name="kind">The client member that was called.</param>
	/// <param name="credentialDomain">The service key of the client, or <see langword="null"/> for the default credential domain.</param>
	/// <returns>The operation context.</returns>
	public static DeviceOperationContext OperationFor(DeviceOperationKind kind, string? credentialDomain = null) =>
		new(kind, ClientRig.HOST, 22, "linux", $"{ClientRig.HOST}:22", credentialDomain: credentialDomain, transportName: TestProtocols.SSH);
}
