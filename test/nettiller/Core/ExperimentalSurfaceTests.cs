// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Pins what of the public surface of <c>NetTiller.Core</c> is still experimental for the endpoint protocols (<c>GBNP0003</c>): a member that gains or loses the mark is a decision, not an accident.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExperimentalSurfaceTests
{
	private const BindingFlags DECLARED = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

	// The kept types and constant, and the members of stable types whose signature names one of the kept types.
	private static readonly string[] _experimental =
	[
		"DeviceCapabilityContext.Endpoint",
		"DeviceEndpointConnectContext.Endpoint",
		"DeviceEndpointLease.Endpoint",
		"DeviceOperationScope.Endpoint",
		"EndpointBuilderExtensions.RemoveEndpointProtocol",
		"EndpointBuilderExtensions.UpdateEndpointProtocol",
		"EndpointLeaseGroups",
		"EndpointProtocolOptions",
		"NetTillerTelemetryNames.NETWORK_TRANSPORT_UDP",
		"ResolvedEndpoint",
	];

	/// <summary>
	/// Verifies that exactly the listed types and members carry the mark.
	/// </summary>
	[Fact]
	public void OnlyTheListedSurface_IsExperimentalForTheEndpointProtocols()
	{
		// Act
		string[] marked =
		[
			.. typeof(DeviceCredentials).Assembly.GetExportedTypes()
				.SelectMany(static type => type.GetMembers(DECLARED).Where(IsMarked).Select(member => $"{type.Name}.{member.Name}").Concat(IsMarked(type) ? [type.Name] : []))
				.Order(StringComparer.Ordinal),
		];

		// Assert
		Assert.Equal(_experimental, marked);
	}

	private static bool IsMarked(MemberInfo member) => member.GetCustomAttribute<ExperimentalAttribute>(inherit: false)?.DiagnosticId == "GBNP0003";
}
