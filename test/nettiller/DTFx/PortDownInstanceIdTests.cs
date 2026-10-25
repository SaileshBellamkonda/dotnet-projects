// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Tests of <see cref="PortDownInputV2.GetInstanceId"/>: the identifier separates runs that must not deduplicate each other.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownInstanceIdTests
{
	private static PortDownInputV2 Input(string? serviceKey = null, params string[] interfaces) =>
		new(new DeviceTargetV2("sw01", "10.0.0.1", ServiceKey: serviceKey), interfaces.Length == 0 ? ["Gi0/1", "Gi0/2"] : interfaces);

	/// <summary>A dry run and a real run of the same interfaces have different identifiers.</summary>
	[Fact]
	public void GetInstanceId_DryRunAndRealRun_Differ()
	{
		// Act & Assert
		Assert.NotEqual(Input().GetInstanceId(), (Input() with { DryRun = true }).GetInstanceId());
	}

	/// <summary>Runs that do other things have different identifiers.</summary>
	[Fact]
	public void GetInstanceId_OtherActions_Differ()
	{
		// Act & Assert
		Assert.NotEqual(Input().GetInstanceId(), (Input() with { Actions = PortDownActions.Diagnose }).GetInstanceId());
	}

	/// <summary>The same device name under another credential domain, the default one included, has another identifier.</summary>
	[Fact]
	public void GetInstanceId_OtherServiceKey_Differs()
	{
		// Act
		string[] ids = [Input().GetInstanceId(), Input("campus").GetInstanceId(), Input("datacenter").GetInstanceId()];

		// Assert
		Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>A blank service key means the default (unkeyed) registration, as a missing one does, so both give the same identifier.</summary>
	/// <param name="serviceKey">A blank service key.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t")]
	public void GetInstanceId_BlankServiceKey_IsTheSameAsNone(string serviceKey)
	{
		// Act & Assert
		Assert.Equal(Input().GetInstanceId(), Input(serviceKey).GetInstanceId());
	}

	/// <summary>The order, the letter case and the surrounding spaces of the interfaces do not matter, and the shape of the identifier is stable.</summary>
	[Fact]
	public void GetInstanceId_SameInterfacesWrittenDifferently_IsTheSame()
	{
		// Act
		string id = Input("campus", "Gi0/1", "Gi0/2").GetInstanceId();

		// Assert
		Assert.Equal(id, Input("campus", " gi0/2", "GI0/1 ").GetInstanceId());
		Assert.Matches("^nt-port:sw01:[0-9A-F]{16}$", id);
	}

	/// <summary>An input without an interface list says so instead of failing inside the computation.</summary>
	[Fact]
	public void GetInstanceId_NullInterfaces_ThrowsInvalidOperation()
	{
		// Arrange
		PortDownInputV2 input = Input() with { Interfaces = null! };

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => input.GetInstanceId());

		// Assert
		Assert.Contains(nameof(PortDownInputV2.Interfaces), failure.Message, StringComparison.Ordinal);
	}
}
