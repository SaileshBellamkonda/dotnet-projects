// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Ui;

/// <summary>
/// Covers the shape of the seam through which a host hands the nonce of the request to a shell.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class UiRequestNonceContractTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheSeam_IsAnInterfaceWithOneReadOnlyNullableString()
	{
		Type contract = typeof(IUiRequestNonce);

		Assert.True(contract.IsInterface);
		PropertyInfo property = Assert.Single(contract.GetProperties());
		Assert.Equal("Nonce", property.Name);
		Assert.Equal(typeof(string), property.PropertyType);
		Assert.True(property.CanRead);
		Assert.False(property.CanWrite);
		Assert.DoesNotContain(contract.GetMethods(), static method => !method.IsSpecialName);
		Assert.Empty(contract.GetInterfaces());
	}
}
