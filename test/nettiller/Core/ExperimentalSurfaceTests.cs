// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Pins what of the public surface of <c>NetTiller.Core</c> is still experimental for the endpoint protocols (<c>GBNP0003</c>) and for the operation streams (<c>GBNP0004</c>): a member that gains or loses a mark is a decision, not an accident.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExperimentalSurfaceTests
{
	private const BindingFlags DECLARED = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

	// The kept types, constant and members.
	private static readonly string[] _experimental =
	[
		"DeviceCapabilityContext.Endpoint",
		"DeviceEndpointLease.Endpoint",
		"DeviceOperationScope.Endpoint",
		"EndpointBuilderExtensions.RemoveEndpointProtocol",
		"EndpointBuilderExtensions.UpdateEndpointProtocol",
		"EndpointLeaseGroups",
		"EndpointProtocolOptions",
		"NetTillerTelemetryNames.NETWORK_TRANSPORT_UDP",
	];

	// The surface of the operation streams.
	private static readonly string[] _experimentalStreams =
	[
		"DeviceEventStream`1",
		"DeviceStreamOptions",
		"DeviceStreamOverflowPolicy",
		"IDeviceOperationRunner.OpenStreamAsync",
	];

	/// <summary>
	/// Verifies that exactly the listed types and members carry the mark.
	/// </summary>
	[Fact]
	public void OnlyTheListedSurface_IsExperimentalForTheEndpointProtocols()
	{
		// Act
		string[] marked = Marked("GBNP0003");

		// Assert
		Assert.Equal(_experimental, marked);
	}

	/// <summary>
	/// Verifies that the surface of the operation streams, and nothing else, carries their mark (<c>GBNP0004</c>).
	/// </summary>
	[Fact]
	public void OnlyTheListedSurface_IsExperimentalForTheOperationStreams() => Assert.Equal(_experimentalStreams, Marked("GBNP0004"));

	private static string[] Marked(string diagnosticId)
	{
		bool IsMarked(MemberInfo member) => member.GetCustomAttribute<ExperimentalAttribute>(inherit: false)?.DiagnosticId == diagnosticId;

		return
		[
			.. typeof(DeviceCredentials).Assembly.GetExportedTypes()
				.SelectMany(type => type.GetMembers(DECLARED).Where(IsMarked).Select(member => $"{type.Name}.{member.Name}").Concat(IsMarked(type) ? [type.Name] : []))
				.Order(StringComparer.Ordinal),
		];
	}
}
