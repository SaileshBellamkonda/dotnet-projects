// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of what the verbs register in the container: the command policy and the options of the package (bound from their configuration section and validated at the start of the host, with the validator of the options and the one that holds the attached
/// lists to their limits), that these are registered once however often and in whatever order the verbs are called, that a validator of another package does not stand in for them, and what the verbs that change or remove a list leave alone.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DenyListsVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Governance.DenyLists";

	private const string SECTION = "NetTiller:Governance:DenyLists";

	private static readonly DangerousCommandList _list = new() { Commands = ["reload"] };

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static IHost HostWith(Dictionary<string, string?> settings, string? domain = null) =>
		Host.CreateDefaultBuilder()
			.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings))
			.ConfigureServices((_, services) => services.AddNetTiller(serviceKey: domain).ConfigureDrivers(static drivers => drivers.AddDefaultDrivers().AddDangerousCommandLists()))
			.Build();

	private static int CountOf<T>(IServiceCollection services) => services.Count(static descriptor => descriptor.ServiceType == typeof(T));

	private static ServiceCollection Configure(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(configure);
		return services;
	}

	#region What the verbs return and register

	/// <summary>
	/// Verifies that every verb returns the scope it was called on, so a verb can follow it in a chain.
	/// </summary>
	[Fact]
	public void Verbs_ReturnTheScopeTheyWereCalledOn()
	{
		// Arrange
		IDriversBuilder?[] returned = new IDriversBuilder?[4];
		IDriversBuilder? scope = null;

		// Act
		_ = new ServiceCollection().AddNetTiller().ConfigureDrivers(drivers =>
		{
			scope = drivers;
			returned[0] = drivers.AddDangerousCommandLists();
			returned[1] = drivers.AddDangerousCommandLists("cisco_ios", _list with { Commands = ["reload", "write erase"] });
			returned[2] = drivers.UpdateDangerousCommandLists("cisco_ios", _list);
			returned[3] = drivers.RemoveDangerousCommandLists("cisco_ios");
		});

		// Assert
		Assert.NotNull(scope);
		Assert.All(returned, returnedScope => Assert.Same(scope, returnedScope));
	}

	/// <summary>
	/// Verifies what the first call registers, once each: the command policy, the options, their binding, and the two validators of the options (the one that holds the options to their ranges and the one that holds the lists to the options), and that no
	/// implementation the call adds lives in NetTiller.Core, only the seam that the policy is registered for does.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_RegistersThePolicyAndTheOptionsWithTheirValidatorsOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		HashSet<ServiceDescriptor> before = [.. services];

		// Act
		_ = nettiller.ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists());
		ServiceDescriptor[] added = [.. services.Where(descriptor => !before.Contains(descriptor))];

		// Assert
		Assert.Equal(1, CountOf<ICommandPolicy>(services));
		Assert.Equal(1, CountOf<ISessionWriteGate>(services));
		Assert.Equal(2, CountOf<IValidateOptions<DenyListsOptions>>(services));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<DenyListsOptions>) && descriptor.ImplementationType == typeof(DenyListsOptionsValidator));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<DenyListsOptions>) && descriptor.ImplementationType == typeof(ListLimitsValidator));
		Assert.Equal(1, CountOf<IConfigureOptions<DenyListsOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<DenyListsOptions>>(services));
		Assert.DoesNotContain(added.Select(static descriptor => descriptor.ImplementationType).OfType<Type>(), static type => type.Namespace?.StartsWith("GoldBull.NetTiller.Core", StringComparison.Ordinal) == true);
		Assert.DoesNotContain(added.Where(static descriptor => descriptor.ServiceType != typeof(ICommandPolicy) && descriptor.ServiceType != typeof(ISessionWriteGate)), static descriptor => descriptor.ServiceType.Namespace?.StartsWith("GoldBull.NetTiller.Core", StringComparison.Ordinal) == true);
	}

	/// <summary>
	/// Verifies that each verb that adds a list registers the policy and the options, and that the verbs that replace and remove a list register nothing, whether or not a list is there.
	/// </summary>
	[Fact]
	public void TheVerbsThatAddRegisterAndTheVerbsThatChangeOrRemoveRegisterNothing()
	{
		// Arrange
		ServiceCollection untouched = Configure(static drivers => drivers.UpdateDangerousCommandLists("cisco_ios", _list).RemoveDangerousCommandLists("cisco_ios").RemoveDangerousCommandLists("acme_os"));
		ServiceCollection baseline = Configure(static _ => { });
		ServiceCollection oneList = Configure(static drivers => drivers.AddDangerousCommandLists("cisco_ios", _list));
		ServiceCollection changed = Configure(static drivers => drivers.AddDangerousCommandLists("cisco_ios", _list).UpdateDangerousCommandLists("cisco_ios", _list with { Commands = ["format"] }).RemoveDangerousCommandLists("cisco_ios"));

		// Assert
		Assert.Equal(baseline.Count, untouched.Count);
		Assert.Equal(1, CountOf<ICommandPolicy>(oneList));
		Assert.Equal(1, CountOf<ISessionWriteGate>(oneList));
		Assert.Equal(2, CountOf<IValidateOptions<DenyListsOptions>>(oneList));
		Assert.Equal(oneList.Count, changed.Count);
	}

	/// <summary>
	/// Verifies that the registrations are one set however the verbs follow each other: the call that adds the lists twice, the call that adds one list after it, and the call that adds the lists again after every list was removed.
	/// </summary>
	[Fact]
	public void TheRegistrations_AreOneSetHoweverOftenTheListsAreAddedAndRemoved()
	{
		// Arrange
		ServiceCollection once = Configure(static drivers => drivers.AddDangerousCommandLists());
		string[] types = ["arista_eos", "cisco_asa", "cisco_ios", "cisco_nxos", "cisco_xr", "fortinet", "huawei", "huawei_vrpv8", "juniper_junos", "linux", "mikrotik_routeros", "nokia_srl", "paloalto_panos", "vyos"];

		// Act
		ServiceCollection again = Configure(drivers =>
		{
			_ = drivers.AddDangerousCommandLists().AddDangerousCommandLists("acme_os", _list);
			foreach (string type in types.Append("acme_os"))
			{
				_ = drivers.RemoveDangerousCommandLists(type);
			}

			_ = drivers.AddDangerousCommandLists();
		});

		// Assert
		Assert.Equal(once.Count, again.Count);
		Assert.Equal(1, CountOf<ICommandPolicy>(again));
		Assert.Equal(1, CountOf<ISessionWriteGate>(again));
		Assert.Equal(2, CountOf<IValidateOptions<DenyListsOptions>>(again));
		Assert.Equal(1, CountOf<IConfigureOptions<DenyListsOptions>>(again));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<DenyListsOptions>>(again));
	}

	/// <summary>
	/// Verifies that a validator of the same options that another package registered earlier does not stand in for the validators of this package: the call still registers its own validators, the binding and the change-token source once, so every validator runs, and
	/// that a removal and a second addition do not register them again.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_WhenAnotherValidatorOfTheOptionsIsRegistered_StillRegistersItsOwnValidatorsAndTheBindingOnce()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = services.AddSingleton<IValidateOptions<DenyListsOptions>>(new ForeignValidator());

		// Act
		_ = nettiller.ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists().RemoveDangerousCommandLists("cisco_ios").AddDangerousCommandLists());

		// Assert
		Assert.Equal(1, CountOf<IConfigureOptions<DenyListsOptions>>(services));
		Assert.Equal(1, CountOf<IOptionsChangeTokenSource<DenyListsOptions>>(services));
		Assert.Equal(3, CountOf<IValidateOptions<DenyListsOptions>>(services));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<DenyListsOptions>) && descriptor.ImplementationType == typeof(DenyListsOptionsValidator));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<DenyListsOptions>) && descriptor.ImplementationType == typeof(ListLimitsValidator));
		Assert.Equal(1, CountOf<ICommandPolicy>(services));
		Assert.Equal(1, CountOf<ISessionWriteGate>(services));
	}

	/// <summary>
	/// Verifies that the policy is registered where the first call is made, so the policies that were registered before it are asked first and those registered after it are asked next, in the order of the registrations.
	/// </summary>
	[Fact]
	public void AddDangerousCommandLists_RegistersThePolicyWhereTheFirstCallIsMade()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder nettiller = services.AddNetTiller();
		_ = services.AddSingleton<ICommandPolicy>(new MarkerPolicy("first"));
		_ = nettiller.ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists());
		_ = services.AddSingleton<ICommandPolicy>(new MarkerPolicy("last"));

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();
		string[] order = [.. provider.GetServices<ICommandPolicy>().Select(static policy => policy is MarkerPolicy marker ? marker.Name : policy.GetType().Name)];

		// Assert
		Assert.Equal(["first", "DangerousCommandPolicy", "last"], order);
	}

	#endregion

	#region The options

	/// <summary>
	/// Verifies that a call from a keyed builder binds the options without a name, besides the information that the lists apply to every credential domain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddDangerousCommandLists_FromAKeyedBuilder_BindsTheOptionsWithoutAName()
	{
		// Arrange
		Dictionary<string, string?> settings = new() { [SECTION + ":MaxPatternLength"] = "512" };
		using IHost host = HostWith(settings, domain: "lab");

		// Act
		await host.StartAsync(Ct);
		FeatureCatalog catalog = host.Services.GetRequiredService<FeatureCatalog>();
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Key == "extension.cisco_ios.dangerous-commands");
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(PACKAGE, finding.Owner);
		Assert.Contains("applies to every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Equal(512, host.Services.GetRequiredService<IOptions<DenyListsOptions>>().Value.MaxPatternLength);
	}

	/// <summary>
	/// Verifies that the options are bound from the section below the governance section of NetTiller, option by option.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddDangerousCommandLists_BindsTheSectionBelowNetTillerGovernance()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			["NetTiller:Governance:DenyLists:MaxPatternLength"] = "512",
			["NetTiller:Governance:DenyLists:MaxPatternsPerList"] = "48",
		};
		using IHost host = HostWith(settings);

		// Act
		await host.StartAsync(Ct);
		DenyListsOptions options = host.Services.GetRequiredService<IOptions<DenyListsOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(512, options.MaxPatternLength);
		Assert.Equal(48, options.MaxPatternsPerList);
	}

	/// <summary>
	/// Verifies that the same option names in the neighbouring sections (the section of NetTiller itself, the governance section itself and the sections of the other governance packages) are not read.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddDangerousCommandLists_DoesNotReadTheNeighbouringSections()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			["NetTiller:MaxPatternLength"] = "11",
			["NetTiller:DenyLists:MaxPatternLength"] = "12",
			["NetTiller:Governance:MaxPatternLength"] = "13",
			["NetTiller:Governance:PolicyEngine:MaxPatternLength"] = "14",
			["DenyLists:MaxPatternLength"] = "15",
			["NetTiller:Governance:DenyLists2:MaxPatternLength"] = "16",
			["NetTiller:Governance:PolicyEngine:MaxPatternsPerList"] = "17",
		};
		using IHost host = HostWith(settings);

		// Act
		await host.StartAsync(Ct);
		DenyListsOptions options = host.Services.GetRequiredService<IOptions<DenyListsOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(128, options.MaxPatternLength);
		Assert.Equal(64, options.MaxPatternsPerList);
	}

	/// <summary>
	/// Verifies that a host with nothing configured starts with the defaults of the options, the lists of the library inside them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddDangerousCommandLists_WithNothingConfigured_StartsTheHostWithTheDefaults()
	{
		// Arrange
		using IHost host = HostWith([]);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await host.StartAsync(Ct));
		DenyListsOptions options = host.Services.GetRequiredService<IOptions<DenyListsOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Null(thrown);
		Assert.Equal(128, options.MaxPatternLength);
		Assert.Equal(64, options.MaxPatternsPerList);
	}

	/// <summary>
	/// Verifies that an invalid value in the configuration fails the start of the host with the message of the validator of the options and nothing else: the validator that holds the lists to the limits leaves a value that is out of range to it.
	/// </summary>
	/// <param name="option">The name of the option in the section.</param>
	/// <param name="value">The configured text.</param>
	/// <param name="expected">The one message that the failure carries.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("MaxPatternLength", "0", "MaxPatternLength must be from 1 to 1024.")]
	[InlineData("MaxPatternLength", "1025", "MaxPatternLength must be from 1 to 1024.")]
	[InlineData("MaxPatternsPerList", "0", "MaxPatternsPerList must be from 1 to 1024.")]
	[InlineData("MaxPatternsPerList", "1025", "MaxPatternsPerList must be from 1 to 1024.")]
	public async Task AddDangerousCommandLists_WithAnInvalidConfiguredValue_FailsTheStartOfTheHost(string option, string value, string expected)
	{
		// Arrange
		using IHost host = HostWith(new Dictionary<string, string?> { [$"{SECTION}:{option}"] = value });

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(expected, Assert.Single(failure.Failures));
	}

	#endregion

	private sealed class ForeignValidator : IValidateOptions<DenyListsOptions>
	{
		public ValidateOptionsResult Validate(string? name, DenyListsOptions options) => ValidateOptionsResult.Skip;
	}

	private sealed class MarkerPolicy(string name) : ICommandPolicy
	{
		public string Name => name;

		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) => CommandPolicyDecision.Allow();
	}
}
