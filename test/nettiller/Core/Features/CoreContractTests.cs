// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureOperations.RequireContract"/>, the guard of a package against a NetTiller.Core of another contract: a package built for the loaded contract is silent, and one built for another is a problem
/// of the features that names it and both contracts, once for each package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreContractTests
{
	private const string OWNER = "Contoso.NetTiller.Audit";

	private const string SEAM = "contract";

	private static string Problem(string owner, int builtFor) =>
		$"NetTiller feature problem on the seam 'contract' (key '{owner}'): The package '{owner}' was built for NetTiller contract {builtFor}; the loaded NetTiller.Core is contract 1. Use a version of the package that is built for it.";

	private static FeatureFinding[] ContractFindings(IServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM)];

	/// <summary>
	/// Verifies the contract of this Core. It rises with a breaking change of the public surface of NetTiller.Core only, so it is 1 for the whole 3.x line: a change of this value is a decision.
	/// </summary>
	[Fact]
	public void Current_IsOne() => Assert.Equal(1, CoreContract.Current);

	/// <summary>
	/// Verifies that a package built for the loaded contract records nothing and that the host starts.
	/// </summary>
	[Fact]
	public void RequireContract_OfTheLoadedContract_RecordsNothing_AndTheHostStarts()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		FeatureOperations.RequireContract(builder, OWNER, CoreContract.Current);
		using ServiceProvider provider = services.BuildServiceProvider();
		provider.GetRequiredService<IStartupValidator>().Validate();

		// Assert
		Assert.Empty(ContractFindings(provider));
	}

	/// <summary>
	/// Verifies that a package built for another contract fails the start of the host with a message that names the package and both contracts.
	/// </summary>
	/// <param name="builtFor">The contract the package was built for.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	public void RequireContract_OfAnotherContract_FailsTheStartNamingThePackageAndBothContracts(int builtFor)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		FeatureOperations.RequireContract(builder, OWNER, builtFor);
		using ServiceProvider provider = services.BuildServiceProvider();
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		// Assert
		Assert.Equal([Problem(OWNER, builtFor)], failure.Failures);
		FeatureFinding finding = Assert.Single(ContractFindings(provider));
		Assert.Equal((OWNER, OWNER, FeatureSeverity.Problem), (finding.Key, finding.Owner, finding.Severity));
	}

	/// <summary>
	/// Verifies that a package records one finding however many of its verbs run and on however many builders, and that each package has its own.
	/// </summary>
	[Fact]
	public void RequireContract_CalledAgain_RecordsOneFindingForEachPackage()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: "lab");

		// Act
		FeatureOperations.RequireContract(builder, OWNER, 2);
		FeatureOperations.RequireContract(builder, OWNER, 2);
		FeatureOperations.RequireContract(keyed, OWNER, 2);
		FeatureOperations.RequireContract(builder, "Contoso.NetTiller.Other", 2);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal([OWNER, "Contoso.NetTiller.Other"], ContractFindings(provider).Select(static finding => finding.Key));
	}

	/// <summary>
	/// Verifies that the guard refuses a missing builder and an owner that is no feature name, whatever the contract.
	/// </summary>
	[Fact]
	public void RequireContract_WithAnInvalidArgument_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithDefaultDrivers();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureOperations.RequireContract(null!, OWNER, 1));
		_ = Assert.Throws<ArgumentNullException>(() => FeatureOperations.RequireContract(builder, null!, 1));
		_ = Assert.Throws<ArgumentException>(() => FeatureOperations.RequireContract(builder, "not a name", 1));
	}
}
