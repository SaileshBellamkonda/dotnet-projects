// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the validator of <see cref="RestConfOptions"/>. The root path follows RFC 8040 section 3.1 (a path on the device itself); the limits are those of the package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfOptionsValidatorTests
{
	private static ValidateOptionsResult Validate(RestConfOptions options, string? name = null) => new RestConfOptionsValidator().Validate(name, options);

	/// <summary>
	/// Verifies that the defaults are valid: discovery of the root, JSON, a bounded timeout and response size.
	/// </summary>
	[Fact]
	public void Validate_TheDefaults_Succeeds()
	{
		// Arrange
		RestConfOptions options = new();

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Null(options.RootPath);
		Assert.Equal(TimeSpan.FromSeconds(30), options.RequestTimeout);
		Assert.Equal(8 * 1024 * 1024, options.MaxResponseBytes);
		Assert.Equal(RestConfEncoding.Json, options.PreferredEncoding);
	}

	/// <summary>
	/// Verifies that the authentication mode has to be a defined one.
	/// </summary>
	[Fact]
	public void Validate_AnUndefinedAuthenticationMode_Fails() => Assert.True(Validate(new() { AuthenticationMode = (RestConfAuthenticationMode)9 }).Failed);

	private const string PIN = "47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFU=";

	/// <summary>
	/// Verifies that the trust mode and the pins agree: pins that would be ignored, and a mode that has nothing to compare with, are refused.
	/// </summary>
	/// <param name="mode">The trust mode.</param>
	/// <param name="pins">The number of pins.</param>
	/// <param name="untrusted">Whether any certificate is accepted.</param>
	/// <param name="valid">Whether the options are valid.</param>
	[Theory]
	[InlineData(RestConfTrustMode.System, 0, false, true)]
	[InlineData(RestConfTrustMode.System, 0, true, true)]
	[InlineData(RestConfTrustMode.System, 1, false, false)]
	[InlineData(RestConfTrustMode.PinnedOnly, 1, false, true)]
	[InlineData(RestConfTrustMode.PinnedOnly, 0, false, false)]
	[InlineData(RestConfTrustMode.PinnedOnly, 1, true, false)]
	[InlineData(RestConfTrustMode.SystemAndPinned, 2, false, true)]
	[InlineData(RestConfTrustMode.SystemAndPinned, 0, false, false)]
	[InlineData(RestConfTrustMode.SystemAndPinned, 1, true, false)]
	[InlineData((RestConfTrustMode)9, 1, false, false)]
	public void Validate_PinsAndTrustMode_MustAgree(RestConfTrustMode mode, int pins, bool untrusted, bool valid)
	{
		RestConfOptions options = new();
		options.Tls.TrustMode = mode;
		options.Tls.AllowUntrustedServerCertificate = untrusted;
		for (int index = 0; index < pins; index++)
		{
			options.Tls.ServerCertificatePins.Add(PIN);
		}

		Assert.Equal(valid, Validate(options).Succeeded);
	}

	/// <summary>
	/// Verifies that a pin that is not the base64 of 32 bytes is refused, with a message that names the member and not the value.
	/// </summary>
	/// <param name="pin">The pin.</param>
	[Theory]
	[InlineData("")]
	[InlineData("canary")]
	[InlineData("not base64 canary !")]
	[InlineData("Y2FuYXJ5")]
	[InlineData("47DEQpj8HBSa+/TImW+5JCeuQeRkm5NMpJWZG3hSuFVjYW5hcnk=")]
	public void Validate_AMalformedPin_Fails(string pin)
	{
		RestConfOptions options = new();
		options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
		options.Tls.ServerCertificatePins.Add(pin);

		string failure = Assert.Single(Validate(options).Failures!);

		Assert.Equal("Tls.ServerCertificatePins must hold only the base64 of a SHA-256 hash (32 bytes).", failure);
	}

	/// <summary>
	/// Verifies the root paths that are accepted.
	/// </summary>
	/// <param name="path">The root path.</param>
	[Theory]
	[InlineData("/")]
	[InlineData("/restconf")]
	[InlineData("/top/restconf/")]
	[InlineData("/a..b/restconf")]
	public void Validate_AnAbsolutePath_Succeeds(string path) => Assert.True(Validate(new() { RootPath = path }).Succeeded);

	/// <summary>
	/// Verifies that a root path with a scheme, a host, a query, a fragment, a dot segment or a control character is refused, with a message that names the member and not the value.
	/// </summary>
	/// <param name="path">The root path.</param>
	[Theory]
	[InlineData("")]
	[InlineData("restconf")]
	[InlineData("http://device/restconf")]
	[InlineData("https://device/restconf")]
	[InlineData("//device/restconf")]
	[InlineData("/restconf?depth=1")]
	[InlineData("/restconf#top")]
	[InlineData("/restconf/../admin")]
	[InlineData("/restconf/%2e%2E/admin")]
	[InlineData("/restconf/.")]
	[InlineData("/rest\\conf")]
	[InlineData("/rest\r\nconf")]
	[InlineData("/rest conf")]
	[InlineData("/restconf%00")]
	[InlineData("/a%2Fb")]
	[InlineData("/a%zz")]
	[InlineData("/100%")]
	public void Validate_ARootPathThatIsNotAPlainAbsolutePath_Fails(string path)
	{
		// Act
		ValidateOptionsResult result = Validate(new() { RootPath = path }, "lab");

		// Assert
		string failure = Assert.Single(result.Failures!);
		Assert.Equal("[lab] RootPath must be null or an absolute path that starts with one '/', without a scheme, host, query, fragment, dot segment, percent sign, backslash, space or control character.", failure);
	}

	/// <summary>
	/// Verifies the bounds of the request timeout.
	/// </summary>
	/// <param name="seconds">The timeout in seconds.</param>
	/// <param name="valid">Whether it is accepted.</param>
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(3600, true)]
	[InlineData(3601, false)]
	public void Validate_TheRequestTimeout_IsBounded(int seconds, bool valid) => Assert.Equal(valid, Validate(new() { RequestTimeout = TimeSpan.FromSeconds(seconds) }).Succeeded);

	/// <summary>
	/// Verifies that the response size has a floor of one byte and a hard ceiling.
	/// </summary>
	/// <param name="bytes">The limit.</param>
	/// <param name="valid">Whether it is accepted.</param>
	[Theory]
	[InlineData(-1, false)]
	[InlineData(0, false)]
	[InlineData(1, true)]
	[InlineData(RestConfOptions.MAX_RESPONSE_BYTES_CEILING, true)]
	[InlineData(RestConfOptions.MAX_RESPONSE_BYTES_CEILING + 1, false)]
	public void Validate_TheResponseSize_IsBounded(int bytes, bool valid) => Assert.Equal(valid, Validate(new() { MaxResponseBytes = bytes }).Succeeded);

	/// <summary>
	/// Verifies that a read-only operation is named by its module and its name (RFC 8040 section 3.6), and that the message does not repeat the entry.
	/// </summary>
	/// <param name="entry">The entry.</param>
	/// <param name="valid">Whether it is accepted.</param>
	[Theory]
	[InlineData("example-ops:ping", true)]
	[InlineData("canary", false)]
	[InlineData("a:canary/b", false)]
	[InlineData("a:*", false)]
	[InlineData("", false)]
	[InlineData(null, false)]
	public void Validate_AReadOnlyOperation_IsAModuleAndAName(string? entry, bool valid)
	{
		// Arrange
		RestConfOptions options = new();
		options.ReadOnlyOperations.Add(entry!);

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.Equal(valid, result.Succeeded);
		Assert.DoesNotContain("canary", result.FailureMessage ?? string.Empty, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the list of read-only operations binds from configuration.
	/// </summary>
	[Fact]
	public void ReadOnlyOperations_BindFromConfiguration()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection([new("NetTiller:RestConf:ReadOnlyOperations:0", "example-ops:ping")]).Build());
		_ = services.AddNetTillerWithDefaultDrivers().UseRestConfProtocol("NetTiller:RestConf");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		RestConfOptions options = provider.GetRequiredService<IOptionsMonitor<RestConfOptions>>().CurrentValue;

		// Assert
		Assert.Equal(["example-ops:ping"], options.ReadOnlyOperations);
	}

	/// <summary>
	/// Verifies that every problem is reported at once, including an encoding that is not defined.
	/// </summary>
	[Fact]
	public void Validate_ReportsEveryProblem()
	{
		// Arrange
		RestConfOptions options = new() { RootPath = "x", RequestTimeout = TimeSpan.Zero, MaxResponseBytes = 0, PreferredEncoding = (RestConfEncoding)7 };

		// Act
		ValidateOptionsResult result = Validate(options);

		// Assert
		Assert.Equal(4, result.Failures!.Count());
	}

	/// <summary>
	/// Verifies that the verb registers the validator, so that invalid options fail when they are read.
	/// </summary>
	[Fact]
	public void UseRestConfProtocol_RegistersTheValidator()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseRestConfProtocol(options => options.RootPath = "http://device");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		_ = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<RestConfOptions>>().CurrentValue);
	}
}
