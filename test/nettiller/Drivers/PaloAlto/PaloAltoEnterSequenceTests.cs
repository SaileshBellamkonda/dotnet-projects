// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Tests of the Enter sequence on <see cref="PaloAltoDriverOptions"/>: the validation at the assignment, and what <c>UpdatePaloAltoDriver</c> does with it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoEnterSequenceTests
{
	private const string DEVICE_TYPE = "paloalto_panos";

	private static DeviceDriverRegistry Build(Action<IDriversBuilder> configure)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(configure: null, serviceKey: null);
		_ = builder.ConfigureDrivers(configure);
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<DeviceDriverRegistry>();
	}

	private static string EnterOf(DeviceDriverRegistry registry)
	{
		Assert.True(registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform));
		return platform.Terminal.EnterSequence;
	}

	/// <summary>
	/// Verifies that the option takes a name or the characters and stores the characters, takes null, and refuses an empty or invalid text without quoting it.
	/// </summary>
	[Fact]
	public void EnterSequence_AtTheAssignment_StoresTheCharactersAndRefusesAnInvalidText()
	{
		// Arrange
		PaloAltoDriverOptions options = new();

		// Act
		ArgumentException invalid = Assert.Throws<ArgumentException>(() => options.EnterSequence = "zz-secret");
		ArgumentException empty = Assert.Throws<ArgumentException>(() => options.EnterSequence = string.Empty);
		options.EnterSequence = "crlf";
		string? named = options.EnterSequence;
		options.EnterSequence = "\n";
		string? characters = options.EnterSequence;
		options.EnterSequence = null;

		// Assert
		Assert.DoesNotContain("zz-secret", invalid.Message, StringComparison.Ordinal);
		Assert.Equal("EnterSequence", empty.ParamName);
		Assert.Equal("\r\n", named);
		Assert.Equal("\n", characters);
		Assert.Null(options.EnterSequence);
	}

	/// <summary>
	/// Verifies that the update verb forwards a sequence to the driver the registry creates, leaves the driver alone when the sequence is unset, and keeps an earlier sequence when a later call leaves it unset.
	/// </summary>
	[Fact]
	public void Update_WithAndWithoutAnEnterSequence_SetsItOrLeavesTheDriversOwn()
	{
		// Arrange
		DeviceDriverRegistry unset = Build(static drivers => drivers.AddPaloAltoDriver().UpdatePaloAltoDriver(static _ => { }));
		DeviceDriverRegistry set = Build(static drivers => drivers.AddPaloAltoDriver().UpdatePaloAltoDriver(static options => options.EnterSequence = "CR"));
		DeviceDriverRegistry kept = Build(static drivers => drivers.AddPaloAltoDriver().UpdatePaloAltoDriver(static options => options.EnterSequence = "CR").UpdatePaloAltoDriver(static _ => { }));

		// Assert
		Assert.Equal("\n", EnterOf(unset));
		Assert.Equal("\r", EnterOf(set));
		Assert.Equal("\r", EnterOf(kept));
	}
}
