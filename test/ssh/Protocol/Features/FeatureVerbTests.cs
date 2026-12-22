// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Adding, removing and updating items: what is registered, what the feature log records and what stops a host.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureVerbTests
{
	private const string NAME = "rot@example.com";

	private const string BUILT_IN = "aes256-ctr";

	[Fact]
	[Trait("Case", "TC-FEAT-001")]
	public void Add_ANewName_IsRegisteredAndRecordedWithItsOwner()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher(NAME)));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Contains(NAME, TestHost.Registry(provider).Ciphers.Names);
		SshFeatureRecord record = Assert.Single(TestHost.Catalog(provider).History, entry => entry.Key == NAME);
		Assert.Equal((SshFeatureSeams.CIPHER, SshFeatureAction.Added, TestHost.OWNER), (record.Seam, record.Action, record.Owner));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-002")]
	public void Add_TheSameNameByTheSameOwner_RegistersOnceWithoutAFinding()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope
			.AddCipher(TestHost.OWNER, new FakeCipher(NAME))
			.AddCipher(TestHost.OWNER, new FakeCipher(NAME)));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(TestHost.Registry(provider).Ciphers.Names, name => name == NAME);
		Assert.DoesNotContain(TestHost.Catalog(provider).Findings, finding => finding.Key == NAME);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-003")]
	public void Add_ANameAnotherPackageHolds_KeepsTheFirstAndStopsTheHost()
	{
		ServiceCollection services = new();
		FakeCipher first = new(NAME);
		services.AddSsh().ConfigureAlgorithms(scope => scope
			.AddCipher(TestHost.OWNER, first)
			.AddCipher(TestHost.OTHER_OWNER, new FakeCipher(NAME)));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
		SshFeatureFinding problem = Assert.Single(TestHost.Catalog(provider).OpenProblems);
		Assert.Equal((SshFeatureSeams.CIPHER, NAME), (problem.Seam, problem.Key));
		Assert.True(TestHost.Registry(provider).Ciphers.TryGet(NAME, out ISshCipherAlgorithm? inForce));
		Assert.Same(first, inForce);
	}

	// Waits for AES-CTR: until then there is no built-in of this name.
	[Fact]
	[Trait("Case", "TC-FEAT-004")]
	[Trait("Category", "Pending")]
	public void Add_TheNameOfABuiltIn_IsAProblemAndLeavesTheBuiltIn()
	{
		ServiceCollection services = new();
		FakeCipher impostor = new(BUILT_IN);
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, impostor));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Contains(TestHost.Catalog(provider).OpenProblems, problem => problem.Key == BUILT_IN);
		Assert.True(TestHost.Registry(provider).Ciphers.TryGet(BUILT_IN, out ISshCipherAlgorithm? inForce));
		Assert.NotSame(impostor, inForce);
	}

	[Theory]
	[Trait("Case", "TC-FEAT-005")]
	[InlineData("")]
	[InlineData("a,b")]
	[InlineData("a b")]
	[InlineData("a@b@c")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void Add_AnInvalidName_IsAProblemAndRegistersNothing(string name)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.AddCipher(TestHost.OWNER, new FakeCipher(name)));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotEmpty(TestHost.Catalog(provider).OpenProblems);
		Assert.DoesNotContain(name, TestHost.Registry(provider).Ciphers.Names);
	}

	// Waits for AES-CTR: until then there is no built-in of this name.
	[Fact]
	[Trait("Case", "TC-FEAT-006")]
	[Trait("Category", "Pending")]
	public void Remove_ABuiltInCipher_TakesItOutAndRecordsTheRemoval()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.RemoveCipher(TestHost.OWNER, BUILT_IN));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.DoesNotContain(BUILT_IN, TestHost.Registry(provider).Ciphers.Names);
		Assert.Contains(TestHost.Catalog(provider).History, record => record.Key == BUILT_IN && record.Action == SshFeatureAction.Removed);
	}

	// Waits for AES-CTR: until then there is no built-in of this name.
	[Fact]
	[Trait("Case", "TC-FEAT-007")]
	[Trait("Category", "Pending")]
	public void Remove_ARemovedItemAgain_IsInformationAndTheHostStarts()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope
			.RemoveCipher(TestHost.OWNER, BUILT_IN)
			.RemoveCipher(TestHost.OWNER, BUILT_IN));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		SshFeatureFinding finding = Assert.Single(TestHost.Catalog(provider).Findings, entry => entry.Key == BUILT_IN);
		Assert.Equal(SshFeatureSeverity.Information, finding.Severity);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-008")]
	public void Remove_AnUnknownName_IsInformationAndChangesNothing()
	{
		ServiceCollection plainServices = new();
		plainServices.AddSsh();
		using ServiceProvider plain = plainServices.BuildServiceProvider();
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope.RemoveCipher(TestHost.OWNER, "gone@example.com"));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.Equal(TestHost.Registry(plain).Ciphers.Names, TestHost.Registry(provider).Ciphers.Names);
		SshFeatureFinding finding = Assert.Single(TestHost.Catalog(provider).Findings, entry => entry.Key == "gone@example.com");
		Assert.Equal(SshFeatureSeverity.Information, finding.Severity);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-009")]
	public void Remove_OneOfTwoItems_LeavesTheOtherAndTheSharedServices()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(scope => scope
			.AddCipher(TestHost.OWNER, new FakeCipher("one@example.com"))
			.AddCipher(TestHost.OWNER, new FakeCipher("two@example.com"))
			.RemoveCipher(TestHost.OWNER, "one@example.com"));
		using ServiceProvider provider = services.BuildServiceProvider();

		TestHost.Start(provider);

		Assert.DoesNotContain("one@example.com", TestHost.Registry(provider).Ciphers.Names);
		Assert.Contains("two@example.com", TestHost.Registry(provider).Ciphers.Names);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-010")]
	public void Update_AnOptionOfABuiltIn_IsInForceAndRecorded()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureTransport(scope => scope.UpdateLimits(TestHost.OWNER, limits => limits.MaximumChannels = 5));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(5, TestHost.Limits(provider).MaximumChannels);
		Assert.Contains(TestHost.Catalog(provider).History, record => record.Seam == SshFeatureSeams.LIMITS && record.Action == SshFeatureAction.Updated);
	}

	[Fact]
	[Trait("Case", "TC-FEAT-011")]
	public void Update_Twice_AppliesBothInTheOrderOfTheCalls()
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureTransport(scope => scope
			.UpdateLimits(TestHost.OWNER, limits => limits.MaximumChannels = 5)
			.UpdateLimits(TestHost.OWNER, limits => limits.MaximumChannels *= 3));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal(15, TestHost.Limits(provider).MaximumChannels);
		Assert.Equal(2, TestHost.Catalog(provider).History.Count(record => record.Seam == SshFeatureSeams.LIMITS && record.Action == SshFeatureAction.Updated));
	}

	[Fact]
	[Trait("Case", "TC-FEAT-012")]
	public void Update_AnItemThatIsNotThere_ChangesNothingAndStopsTheHost()
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();

		bool act = SshFeatureOperations.Update(builder, TestHost.OWNER, SshFeatureSeams.CIPHER, "gone@example.com", SshFeatureScope.Builder);

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.False(act);
		Assert.DoesNotContain(TestHost.Catalog(provider).History, record => record.Key == "gone@example.com");
		Assert.Throws<OptionsValidationException>(() => TestHost.Start(provider));
	}
}
