// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Governance.DenyLists;

/// <summary>
/// Tests of <see cref="ListLimitsValidator"/>: the lists that are attached to the platforms of the registry are held to the limits of the options when the host starts, one message for each platform and option (an alias is its platform), a message names the
/// platform and the limit and never a command, a value of an option that is out of range is left to the validator of the options, and the limits are applied to the lists that a host attached as well.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ListLimitsValidatorTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string[] FailuresFor(DenyListsOptions options, Action<IDriversBuilder>? more = null)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
			_ = drivers.AddEveryDriver().AddDangerousCommandLists();
			more?.Invoke(drivers);
		});
		using ServiceProvider provider = services.BuildServiceProvider();
		ListLimitsValidator validator = new(provider.GetRequiredService<DeviceDriverRegistry>());
		return [.. validator.Validate(name: null, options).Failures ?? []];
	}

	/// <summary>
	/// Verifies that the lists of the library are inside the default limits, so a container that adds them and configures nothing starts.
	/// </summary>
	[Fact]
	public void Validate_TheLibraryListsWithTheDefaultOptions_Succeeds()
	{
		// Act
		string[] failures = FailuresFor(new DenyListsOptions());

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>
	/// Verifies that a command limit that some commands exceed is one message for each platform that holds such a command, in the order of the registry, an alias of a platform is not reported again, and no message shows a command.
	/// </summary>
	[Fact]
	public void Validate_ALowerCommandLimit_ReportsEachPlatformWithALongerCommandOnce()
	{
		// Act
		string[] failures = FailuresFor(new DenyListsOptions { MaxPatternLength = 20 });

		// Assert
		Assert.Equal(
			[
				"The list of dangerous commands of the platform 'fortinet' holds a command longer than MaxPatternLength (20) characters.",
				"The list of dangerous commands of the platform 'huawei' holds a command longer than MaxPatternLength (20) characters.",
				"The list of dangerous commands of the platform 'huawei_vrpv8' holds a command longer than MaxPatternLength (20) characters.",
				"The list of dangerous commands of the platform 'juniper_junos' holds a command longer than MaxPatternLength (20) characters.",
				"The list of dangerous commands of the platform 'linux' holds a command longer than MaxPatternLength (20) characters.",
				"The list of dangerous commands of the platform 'mikrotik_routeros' holds a command longer than MaxPatternLength (20) characters.",
				"The list of dangerous commands of the platform 'nokia_srl' holds a command longer than MaxPatternLength (20) characters.",
				"The list of dangerous commands of the platform 'paloalto_panos' holds a command longer than MaxPatternLength (20) characters.",
			],
			failures);
		Assert.DoesNotContain(failures, static failure => failure.Contains("zeroize", StringComparison.Ordinal) || failure.Contains("reboot", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a list limit that some lists exceed is one message for each platform whose list holds more commands, and that a list of exactly the limit is no failure.
	/// </summary>
	[Fact]
	public void Validate_ALowerListLimit_ReportsEachPlatformWithMoreCommandsOnce()
	{
		// Act
		string[] failures = FailuresFor(new DenyListsOptions { MaxPatternsPerList = 5 });

		// Assert
		Assert.Equal(
			[
				"The list of dangerous commands of the platform 'cisco_ios' holds more than MaxPatternsPerList (5) commands.",
				"The list of dangerous commands of the platform 'linux' holds more than MaxPatternsPerList (5) commands.",
				"The list of dangerous commands of the platform 'mikrotik_routeros' holds more than MaxPatternsPerList (5) commands.",
			],
			failures);
	}

	/// <summary>
	/// Verifies that both limits are reported for a platform that exceeds both, a list of commands of exactly the limit is accepted, and a command one character longer is not: a host that attached a list of its own is held to the limits like the library.
	/// </summary>
	[Fact]
	public void Validate_AListOfAHost_IsHeldToBothLimitsAtTheirEdges()
	{
		// Arrange
		DangerousCommandList atTheEdge = new() { Commands = [new string('a', 128), .. Enumerable.Range(0, 63).Select(static index => $"c{index}")] };
		DangerousCommandList over = new() { Commands = [new string('a', 129), .. Enumerable.Range(0, 64).Select(static index => $"c{index}")] };

		// Act
		string[] accepted = FailuresFor(new DenyListsOptions(), static drivers => drivers.UpdateDangerousCommandLists("linux", new DangerousCommandList { Commands = [new string('a', 128), .. Enumerable.Range(0, 63).Select(static index => $"c{index}")] }));
		string[] refused = FailuresFor(new DenyListsOptions(), static drivers => drivers.UpdateDangerousCommandLists("linux", new DangerousCommandList { Commands = [new string('a', 129), .. Enumerable.Range(0, 64).Select(static index => $"c{index}")] }));

		// Assert
		Assert.Equal(64, atTheEdge.Commands.Count);
		Assert.Equal(65, over.Commands.Count);
		Assert.Empty(accepted);
		Assert.Equal(
			[
				"The list of dangerous commands of the platform 'linux' holds more than MaxPatternsPerList (64) commands.",
				"The list of dangerous commands of the platform 'linux' holds a command longer than MaxPatternLength (128) characters.",
			],
			refused);
	}

	/// <summary>
	/// Verifies that an option outside its own range is not judged here, so that one wrong value is one message of the validator of the options: the validation is skipped.
	/// </summary>
	/// <param name="length">The value of <see cref="DenyListsOptions.MaxPatternLength"/>.</param>
	/// <param name="count">The value of <see cref="DenyListsOptions.MaxPatternsPerList"/>.</param>
	[Theory]
	[InlineData(0, 64)]
	[InlineData(1025, 64)]
	[InlineData(128, 0)]
	[InlineData(128, 1025)]
	public void Validate_AnOptionOutOfItsRange_IsSkipped(int length, int count)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddEveryDriver().AddDangerousCommandLists());
		using ServiceProvider provider = services.BuildServiceProvider();
		ListLimitsValidator validator = new(provider.GetRequiredService<DeviceDriverRegistry>());

		// Act
		ValidateOptionsResult result = validator.Validate(name: null, new DenyListsOptions { MaxPatternLength = length, MaxPatternsPerList = count });

		// Assert
		Assert.True(result.Skipped);
	}

	/// <summary>
	/// Verifies that an option at the edge of its own range is judged and not skipped (1 and 1024 are values of the options), and that the judgement of the lists of the library is what the value says: the smallest limits fail them and the largest do not.
	/// </summary>
	/// <param name="length">The value of <see cref="DenyListsOptions.MaxPatternLength"/>.</param>
	/// <param name="count">The value of <see cref="DenyListsOptions.MaxPatternsPerList"/>.</param>
	/// <param name="succeeds">Whether the lists of the library hold to the limits.</param>
	[Theory]
	[InlineData(1, 64, false)]
	[InlineData(1024, 64, true)]
	[InlineData(128, 1, false)]
	[InlineData(128, 1024, true)]
	public void Validate_AnOptionAtTheEdgeOfItsRange_IsJudgedAndNotSkipped(int length, int count, bool succeeds)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddEveryDriver().AddDangerousCommandLists());
		using ServiceProvider provider = services.BuildServiceProvider();
		ListLimitsValidator validator = new(provider.GetRequiredService<DeviceDriverRegistry>());

		// Act
		ValidateOptionsResult result = validator.Validate(name: null, new DenyListsOptions { MaxPatternLength = length, MaxPatternsPerList = count });

		// Assert
		Assert.False(result.Skipped);
		Assert.Equal(succeeds, result.Succeeded);
	}

	/// <summary>
	/// Verifies that the options the host configures lower the limit that the start of the host applies: a limit that a list of the library exceeds fails the start with the messages of the validator, and nothing else.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Start_WithALowerConfiguredLimit_FailsWithTheMessagesOfTheListsThatExceedIt()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureAppConfiguration(static (_, configuration) => configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Governance:DenyLists:MaxPatternLength"] = "25" }))
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddEveryDriver().AddDangerousCommandLists()))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(
			[
				"The list of dangerous commands of the platform 'mikrotik_routeros' holds a command longer than MaxPatternLength (25) characters.",
				"The list of dangerous commands of the platform 'nokia_srl' holds a command longer than MaxPatternLength (25) characters.",
				"The list of dangerous commands of the platform 'paloalto_panos' holds a command longer than MaxPatternLength (25) characters.",
			],
			failure.Failures);
	}
}
