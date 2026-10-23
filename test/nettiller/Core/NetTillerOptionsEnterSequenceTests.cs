// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerOptions.EnterSequence"/> and <see cref="NetTillerOptions.EnterSequences"/>: how the validator judges them, and that they bind from configuration as strings, the names included.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOptionsEnterSequenceTests
{
	private static readonly NetTillerOptionsValidator _validator = new();

	private static string[] FailuresOf(Action<NetTillerOptions> configure)
	{
		NetTillerOptions options = new();
		configure(options);
		ValidateOptionsResult result = _validator.Validate(null, options);
		return [.. result.Failures ?? []];
	}

	/// <summary>
	/// Verifies that unset values, the characters and the names are valid, in the setting of the domain and in the map.
	/// </summary>
	[Fact]
	public void Validate_WithValidSettings_Succeeds()
	{
		// Act
		string[] failures = FailuresOf(static o =>
		{
			o.EnterSequence = "CR";
			o.EnterSequences["mikrotik_routeros"] = "\r";
			o.EnterSequences["cisco_ios"] = "crlf";
		});

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>
	/// Verifies that an invalid setting of the domain is one failure with a fixed text that does not repeat the value.
	/// </summary>
	[Fact]
	public void Validate_WithAnInvalidSettingOfTheDomain_Fails()
	{
		// Act
		string[] failures = FailuresOf(static o => o.EnterSequence = "zz-secret");

		// Assert
		string failure = Assert.Single(failures);
		Assert.Equal("EnterSequence is not valid: " + EnterSequenceText.INVALID_MESSAGE, failure);
		Assert.DoesNotContain("zz-secret", failure, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an empty setting of the domain fails like a blank host does, and that the map reports a blank key and each invalid value on its own.
	/// </summary>
	[Fact]
	public void Validate_WithAnEmptySettingAndAnInvalidMap_ReportsEachProblem()
	{
		// Act
		string[] failures = FailuresOf(static o =>
		{
			o.EnterSequence = string.Empty;
			o.EnterSequences[" "] = "CR";
			o.EnterSequences["linux"] = "x";
			o.EnterSequences["frr"] = string.Empty;
		});

		// Assert
		Assert.Equal(
			[
				"EnterSequence is not valid: " + EnterSequenceText.EMPTY_MESSAGE,
				"EnterSequences must not hold a blank device type.",
				"EnterSequences['linux'] is not valid: " + EnterSequenceText.INVALID_MESSAGE,
				"EnterSequences['frr'] is not valid: " + EnterSequenceText.EMPTY_MESSAGE,
			],
			failures);
	}

	/// <summary>
	/// Verifies that the values bind from configuration as the strings they are, which is how the names reach a setting that an environment variable or an argument holds.
	/// </summary>
	[Fact]
	public void Bind_FromConfiguration_ReadsTheNamesAndTheMapAsStrings()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["EnterSequence"] = "CR",
			["EnterSequences:mikrotik_routeros"] = "CRLF",
			["EnterSequences:Cisco_IOS"] = "LF",
		}).Build();
		NetTillerOptions options = new();

		// Act
		configuration.Bind(options);

		// Assert
		Assert.Equal("CR", options.EnterSequence);
		Assert.Equal("CRLF", options.EnterSequences["mikrotik_routeros"]);
		Assert.Equal("LF", options.EnterSequences["cisco_ios"]);
		Assert.Empty(FailuresOf(o =>
		{
			o.EnterSequence = options.EnterSequence;
			foreach (KeyValuePair<string, string> pair in options.EnterSequences)
			{
				o.EnterSequences[pair.Key] = pair.Value;
			}
		}));
	}
}
