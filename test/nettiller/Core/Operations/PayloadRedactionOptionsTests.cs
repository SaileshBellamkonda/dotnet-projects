// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental payload redaction

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// Tests of <see cref="PayloadRedactionOptions"/>: the default names, the binding from the <c>PayloadRedaction</c> subsection of the section of a credential domain, and the validation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PayloadRedactionOptionsTests
{
	private static ServiceProvider Build(string? serviceKey, params (string Key, string Value)[] values)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build());
		_ = services.AddNetTiller("NetTiller", serviceKey);
		return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
	}

	private static PayloadRedactionOptions Read(ServiceProvider provider, string? serviceKey) =>
		provider.GetRequiredService<IOptionsMonitor<PayloadRedactionOptions>>().Get(serviceKey ?? Options.DefaultName);

	/// <summary>
	/// Verifies the names that are redacted when nothing is configured.
	/// </summary>
	[Fact]
	public void Options_WithoutConfiguration_HaveTheDefaultNames()
	{
		using ServiceProvider provider = Build(serviceKey: null);

		IList<string> names = Read(provider, serviceKey: null).RedactedNames;

		Assert.Superset(
			new HashSet<string>(["password", "secret", "passphrase", "private-key", "community", "token", "auth-key", "priv-key", "psk", "key"], StringComparer.Ordinal),
			new HashSet<string>(names, StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that configured names are added to the defaults, for the default domain and for a keyed one.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void Options_AreBoundFromThePayloadRedactionSubsection_AndAddToTheDefaults(string? serviceKey)
	{
		using ServiceProvider provider = Build(serviceKey, ("NetTiller:PayloadRedaction:RedactedNames:0", "serial"));

		IList<string> names = Read(provider, serviceKey).RedactedNames;

		Assert.Contains("serial", names);
		Assert.Contains("password", names);
	}

	/// <summary>
	/// Verifies the validation of a name and of the number of names, with a failure that names the domain and the position and not the value.
	/// </summary>
	[Theory]
	[InlineData(" ")]
	[InlineData("a\nb")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
	public void Options_WithABadName_FailValidation(string name)
	{
		using ServiceProvider provider = Build("lab", ("NetTiller:PayloadRedaction:RedactedNames:0", name));

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => Read(provider, "lab"));

		Assert.StartsWith("[lab] PayloadRedaction:RedactedNames[", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that 256 names of 64 characters pass and one more name fails.
	/// </summary>
	[Fact]
	public void Options_AtTheBounds_PassAndPastThemFail()
	{
		PayloadRedactionOptionsValidator validator = new();
		PayloadRedactionOptions options = new();
		options.RedactedNames.Clear();
		for (int index = 0; index < 256; index++)
		{
			options.RedactedNames.Add(new string('a', 64));
		}

		Assert.True(validator.Validate(name: null, options).Succeeded);
		options.RedactedNames.Add("b");
		Assert.StartsWith("PayloadRedaction:RedactedNames holds", Assert.Single(validator.Validate(name: null, options).Failures!), StringComparison.Ordinal);
		options.RedactedNames.Clear();
		options.RedactedNames.Add(null!);
		Assert.True(validator.Validate(name: null, options).Failed);
	}
}
