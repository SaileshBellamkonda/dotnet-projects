// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Dashboards;

/// <summary>The cases of the catalog and store contracts that need no implementation.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogContractTests
{
	/// <summary>Every store operation is made for a user.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-001")]
	public void StoreOperations_TakeThePrincipalFirst()
	{
		MethodInfo[] operations = typeof(IDashboardStore).GetMethods();

		Assert.NotEmpty(operations);
		Assert.All(operations, static operation => Assert.Equal(typeof(DashboardPrincipal), operation.GetParameters()[0].ParameterType));
	}

	/// <summary>No catalog operation lets the caller name a user, a principal or a role.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-002")]
	public void CatalogOperations_TakeNoUser()
	{
		MethodInfo[] operations = typeof(IDashboardCatalog).GetMethods();

		Assert.NotEmpty(operations);
		Assert.All(
			operations.SelectMany(static operation => operation.GetParameters()),
			static parameter =>
			{
				Assert.NotEqual(typeof(DashboardPrincipal), parameter.ParameterType);
				Assert.DoesNotContain("user", parameter.Name, StringComparison.OrdinalIgnoreCase);
				Assert.DoesNotContain("role", parameter.Name, StringComparison.OrdinalIgnoreCase);
				Assert.DoesNotContain("subject", parameter.Name, StringComparison.OrdinalIgnoreCase);
			});
	}

	/// <summary>An owner needs an issuer and a subject, and the sign-in scheme is no issuer.</summary>
	/// <param name="issuer">The issuer.</param>
	/// <param name="subject">The subject.</param>
	[Theory]
	[Trait("Case", "TC-CATALOG-003")]
	[InlineData("", "ann")]
	[InlineData(" ", "ann")]
	[InlineData("https://idp", "")]
	[InlineData("OpenIdConnect", "ann")]
	public void Principal_WithoutIssuerOrSubject_Throws(string issuer, string subject)
		=> Assert.Throws<ArgumentException>(() => new DashboardPrincipal(issuer, subject));

	/// <summary>Only a success carries a value.</summary>
	[Fact]
	[Trait("Case", "TC-CATALOG-004")]
	public void Result_CarriesAValueOnlyOnSuccess()
	{
		Assert.Equal("v", DashboardResult<string>.Ok("v").Value);
		Assert.Equal(DashboardStatus.Ok, DashboardResult<string>.Ok("v").Status);

		DashboardResult<string> refused = DashboardResult<string>.Failure(DashboardStatus.Invalid, ["too wide"]);

		Assert.Null(refused.Value);
		Assert.Equal(["too wide"], refused.Errors);
		Assert.Throws<ArgumentOutOfRangeException>(static () => DashboardResult<string>.Failure(DashboardStatus.Ok));
		Assert.Throws<ArgumentOutOfRangeException>(static () => DashboardResult.Failure(DashboardStatus.Ok));
	}
}
