// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client;

/// <summary>
/// Verifies that <see cref="ServiceNowParms.Clone"/> and its override return an independent deep copy of the same runtime type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ServiceNowParmsCloneTests
{
	/// <summary>
	/// Verifies that the copy of the base parameters has the same values and its own field list.
	/// </summary>
	[Fact]
	public void Clone_OfServiceNowParms_ReturnsAnIndependentCopy()
	{
		// Arrange
		ServiceNowParms original = new()
		{
			DisplayValuePreference = ServiceNowEnums.DisplayValuePreference.All,
			Fields = new List<string> { "sys_id" },
			View = "mobile",
		};

		// Act
		ServiceNowParms copy = original.Clone();
		List<string> copiedFields = Assert.IsType<List<string>>(copy.Fields);
		copiedFields.Add("number");

		// Assert
		Assert.IsType<ServiceNowParms>(copy);
		Assert.NotSame(original, copy);
		Assert.Equal(ServiceNowEnums.DisplayValuePreference.All, copy.DisplayValuePreference);
		Assert.Equal("mobile", copy.View);
		Assert.Equal(["sys_id"], original.Fields);
	}

	/// <summary>
	/// Verifies that the copy of the extended parameters is typed as extended and carries the paging values.
	/// </summary>
	[Fact]
	public void Clone_OfServiceNowParmsExtended_ReturnsAnIndependentExtendedCopy()
	{
		// Arrange
		ServiceNowParmsExtended original = new("active=true") { Fields = new List<string> { "sys_id" }, Limit = 10, Offset = 20 };

		// Act
		ServiceNowParmsExtended copy = original.Clone();
		Assert.IsType<List<string>>(copy.Fields).Add("number");
		copy.Offset = 30;

		// Assert
		Assert.NotSame(original, copy);
		Assert.Equal("active=true", copy.QueryString);
		Assert.Equal(10, copy.Limit);
		Assert.Equal(20, original.Offset);
		Assert.Equal(["sys_id"], original.Fields);
	}

	/// <summary>
	/// Verifies that a copy made through the base type keeps the runtime type.
	/// </summary>
	[Fact]
	public void Clone_ThroughTheBaseType_KeepsTheRuntimeType()
	{
		// Arrange
		ServiceNowParms original = new ServiceNowParmsExtended("active=true");

		// Act
		ServiceNowParms copy = original.Clone();

		// Assert
		Assert.Equal("active=true", Assert.IsType<ServiceNowParmsExtended>(copy).QueryString);
	}
}
