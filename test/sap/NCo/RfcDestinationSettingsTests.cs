// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Sap.NCo;

/// <summary>
/// Tests of the destinations that are read from configuration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RfcDestinationSettingsTests
{
	/// <summary>
	/// Verifies that keys are read without regard to case under the names of NCo, and that an empty value is left out.
	/// </summary>
	[Fact]
	public void Read_UsesTheNamesOfNCoAndSkipsEmptyValues()
	{
		// Arrange
		IConfiguration section = Section(("ERP:ashost", "sap.example.com"), ("ERP:SysNr", "00"), ("ERP:saprouter", ""));

		// Act
		IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> destinations = RfcDestinationSettings.Read(section);

		// Assert
		Assert.Equal(["ASHOST", "SYSNR"], Assert.Single(destinations).Value.Keys.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a destination that cannot work is reported, without any configured value.
	/// </summary>
	/// <param name="settings">The settings, as <c>key=value</c> pairs separated by semicolons.</param>
	/// <param name="problem">The expected part of the message.</param>
	[Theory]
	[InlineData("ASHOST=secret-host;SYSNR=00;PASSWORD=secret", "'PASSWORD' is not an NCo parameter")]
	[InlineData("USER=secret", "exactly one of ASHOST, MSHOST and WSHOST")]
	[InlineData("ASHOST=secret;SYSNR=00;MSHOST=secret;SYSID=X", "exactly one of ASHOST, MSHOST and WSHOST")]
	[InlineData("ASHOST=secret", "ASHOST needs SYSNR or ASSERV")]
	[InlineData("MSHOST=secret", "MSHOST needs SYSID or MSSERV")]
	[InlineData("WSHOST=secret", "WSHOST needs WSPORT")]
	public void Read_OnAnUnusableDestination_ThrowsWithoutValues(string settings, string problem)
	{
		ArgumentNullException.ThrowIfNull(settings);

		IConfiguration section = Section([.. settings.Split(';').Select(static pair => pair.Split('=')).Select(static pair => ($"ERP:{pair[0]}", pair[1]))]);

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => RfcDestinationSettings.Read(section));

		Assert.Contains(problem, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("secret", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a section without a destination, as a wrong section path gives, is an error.
	/// </summary>
	[Fact]
	public void Read_OnAnEmptySection_Throws()
	{
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => RfcDestinationSettings.Read(Section()));

		Assert.Contains("no destination", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Builds a configuration from keys and values.</summary>
	/// <param name="settings">The settings.</param>
	/// <returns>The configuration.</returns>
	private static IConfiguration Section(params (string Key, string Value)[] settings) =>
		new ConfigurationBuilder()
			.AddInMemoryCollection(settings.Select(static setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)))
			.Build();
}
