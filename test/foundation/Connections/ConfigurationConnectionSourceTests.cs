// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>Tests how <c>Connections:{name}</c> of the configuration becomes a definition.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigurationConnectionSourceTests
{
	private static readonly Dictionary<string, string?> _settings = new()
	{
		["Connections:crm:Type"] = "http",
		["Connections:crm:AllowedSteps:0"] = "Mail/*",
		["Connections:crm:AllowedSteps:1"] = "Http/Get",
		["Connections:crm:BaseAddress"] = "https://crm.example/api/",
		["Connections:crm:Auth:Kind"] = "Bearer",
		["Connections:shell:Type"] = "SSH",
		["Connections:admin:Type"] = "ssh",
		["Connections:admin:AllowedSteps:0"] = "Http/Get",
	};

	// The type and the allowed steps have members of their own; every other key below the name is a setting.
	[Fact]
	public async Task GetAsync_BindsTheTypeTheAllowedStepsAndTheSettings()
	{
		using ConnectionHost host = new(_settings);

		ConnectionDefinition definition = await host.GetAsync("crm");

		Assert.Equal("crm", definition.Name);
		Assert.Equal("http", definition.Type);
		Assert.Equal(["Mail/*", "Http/Get"], definition.AllowedSteps);
		Assert.Equal(["Auth:Kind", "BaseAddress"], definition.Settings.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("Bearer", definition.Settings["auth:kind"]);
		Assert.Empty(definition.OwnerStepPrefixes);
	}

	[Theory]
	[InlineData("missing")]
	[InlineData("")]
	[InlineData("crm:Auth")]
	public async Task GetAsync_OfANameThatNoConnectionHas_ReturnsNull(string name)
	{
		using ConnectionHost host = new(_settings);

		Assert.Null(await host.Source.GetAsync(name, TestContext.Current.CancellationToken));
	}

	// The name compares as configuration keys do, and the definition carries the name as it is configured.
	[Fact]
	public async Task GetAsync_OfTheNameInAnotherCase_KeepsTheConfiguredName()
	{
		using ConnectionHost host = new(_settings);

		Assert.Equal("crm", (await host.GetAsync("CRM")).Name);
	}

	[Fact]
	public async Task GetAsync_WithoutAType_Fails()
	{
		using ConnectionHost host = new(new Dictionary<string, string?> { ["Connections:crm:BaseAddress"] = "https://crm.example/" });

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => host.GetAsync("crm"));

		Assert.Contains("crm", exception.Message, StringComparison.Ordinal);
	}

	// A list written as one value would otherwise read as no list, which admits every step.
	[Fact]
	public async Task GetAsync_WithAllowedStepsThatAreNotAList_Fails()
	{
		using ConnectionHost host = new(new Dictionary<string, string?> { ["Connections:crm:Type"] = "http", ["Connections:crm:AllowedSteps"] = "Mail/*" });

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => host.GetAsync("crm"));

		Assert.Contains("AllowedSteps", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Mail", exception.Message, StringComparison.Ordinal);
	}

	// The guard is registered once before and once after the connections, and its type compares without case.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task GuardedType_AdmitsItsOwnerAndTheNamedSteps(bool registeredFirst)
	{
		static void Guard(IServiceCollection services) => services.AddSingleton(new GuardedConnectionType("ssh", ["Ssh/"]));
		using ConnectionHost host = new(_settings, registeredFirst ? Guard : null, registeredFirst ? null : Guard);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		ConnectionException refused = await Assert.ThrowsAsync<ConnectionException>(
			() => host.Source.GetForStepAsync("shell", "Http/Get", cancellationToken).AsTask());
		ConnectionDefinition owned = await host.Source.GetForStepAsync("shell", "Ssh/Run", cancellationToken);
		ConnectionDefinition named = await host.Source.GetForStepAsync("admin", "Http/Get", cancellationToken);
		ConnectionDefinition unchecked_ = await host.GetAsync("shell");

		Assert.Equal(ConnectionFailureReason.StepNotAllowed, refused.Reason);
		Assert.Equal(["Ssh/"], owned.OwnerStepPrefixes);
		Assert.Equal("admin", named.Name);
		Assert.Equal("shell", unchecked_.Name);
	}
}
